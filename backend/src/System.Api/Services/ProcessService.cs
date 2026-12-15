using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using System.Api.Configuration;
using System.Api.Data;
using System.Api.DTO.Common;
using System.Api.DTO.Process;
using System.Api.Interfaces;
using System.Api.Models;
using System.Api.Models.Enums;

namespace System.Api.Services;

public sealed class ProcessService(
    AppDbContext db,
    IStorage storage,
    IOptions<AppOptions> options) : IProcessService
{
    private const int MaxAllowedDrivers = 3;
    private const int ExpiringSoonDays = 30;

    public async Task<StartProcessResponse> StartProcessAsync(long userId, StartProcessRequest request, CancellationToken cancellationToken)
    {
        var user = await db.Usuarios
            .FirstOrDefaultAsync(u => u.Id == userId && u.AnonimizadoEm == null, cancellationToken)
            ?? throw AppException.NotFound("Usuário não encontrado.");

        if (!request.ConfirmsNewVehicleOnly)
        {
            throw AppException.Validation("É necessário confirmar que deseja apenas veículo zero quilômetro.");
        }

        var hasActiveProcess = await db.Processos
            .AnyAsync(p => p.UsuarioId == userId && p.Status != StatusProcesso.COMPLETED, cancellationToken);

        if (hasActiveProcess)
        {
            throw AppException.Conflict("Usuário já possui um processo em andamento.");
        }

        var now = DateTime.UtcNow;
        var process = new Processo
        {
            UsuarioId = userId,
            TipoPerfil = request.ProfileType,
            TipoDeficiencia = request.DisabilityType,
            Status = StatusProcesso.DRAFT,
            AceiteZeroKmEm = now,
            CriadoEm = now,
            AtualizadoEm = now,
        };

        db.Processos.Add(process);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" })
        {
            throw AppException.Conflict("Usuário já possui um processo em andamento.");
        }

        return new StartProcessResponse(
            process.Id,
            process.TipoPerfil,
            process.TipoDeficiencia,
            0,
            process.Status,
            process.CriadoEm);
    }

    public async Task<AddDriverResponse> AddDriverAsync(long userId, long processId, AddDriverRequest request, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        if (process.Status == StatusProcesso.COMPLETED)
        {
            throw AppException.Conflict("Não é possível adicionar condutores a um processo concluído.");
        }

        if (process.TipoPerfil != TipoPerfil.PCD_NON_DRIVER)
        {
            throw AppException.Forbidden("Apenas perfis PCD não condutor podem cadastrar condutores autorizados.");
        }

        string? normalizedCpf = null;
        if (!string.IsNullOrWhiteSpace(request.Cpf))
        {
            normalizedCpf = CpfAttribute.Value.TryNormalize(request.Cpf, out var cpfValue)
                ? cpfValue
                : throw AppException.Validation("CPF inválido.");
        }

        string? normalizedCnh = null;
        if (!string.IsNullOrWhiteSpace(request.Cnh))
        {
            normalizedCnh = CnhAttribute.Value.TryNormalize(request.Cnh, out var cnhValue)
                ? cnhValue
                : throw AppException.Validation("CNH inválida.");
        }

        var existingDrivers = await db.CondutoresAutorizados
            .Where(c => c.ProcessoId == processId)
            .ToListAsync(cancellationToken);

        if (existingDrivers.Count >= MaxAllowedDrivers)
        {
            throw AppException.Conflict("Limite máximo de 3 condutores autorizados atingido.");
        }

        if (normalizedCpf is not null && existingDrivers.Any(c => c.Cpf == normalizedCpf))
        {
            throw AppException.Conflict("Já existe um condutor cadastrado com este CPF neste processo.");
        }

        short nextPosition;
        if (request.Position.HasValue)
        {
            if (request.Position.Value < 1 || request.Position.Value > MaxAllowedDrivers)
            {
                throw AppException.Validation("A posição do condutor deve ser entre 1 e 3.");
            }

            if (existingDrivers.Any(c => c.Posicao == request.Position.Value))
            {
                throw AppException.Conflict("Já existe um condutor cadastrado nesta posição.");
            }

            nextPosition = request.Position.Value;
        }
        else
        {
            nextPosition = (short)Enumerable.Range(1, MaxAllowedDrivers)
                .First(p => existingDrivers.All(c => c.Posicao != p));
        }

        long? linkedUserId = null;
        if (normalizedCpf is not null)
        {
            var systemUser = await db.Usuarios
                .FirstOrDefaultAsync(u => u.Cpf == normalizedCpf && u.AnonimizadoEm == null, cancellationToken);
            if (systemUser is not null)
            {
                linkedUserId = systemUser.Id;
            }
        }

        var nome = string.IsNullOrWhiteSpace(request.FullName) ? null : request.FullName.Trim();
        var now = DateTime.UtcNow;
        var driver = new CondutorAutorizado
        {
            ProcessoId = processId,
            UsuarioId = linkedUserId,
            Posicao = nextPosition,
            Nome = nome,
            Cpf = normalizedCpf,
            CnhNumero = normalizedCnh,
            CnhValidade = request.CnhExpiresAt,
            Parentesco = request.Relationship,
            CriadoEm = now,
        };

        db.CondutoresAutorizados.Add(driver);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" })
        {
            throw AppException.Conflict("Já existe um condutor cadastrado com este CPF ou posição neste processo.");
        }

        var count = existingDrivers.Count + 1;
        return new AddDriverResponse(driver.Id, driver.Nome ?? $"Condutor {driver.Posicao}", count, MaxAllowedDrivers, "REGISTERED");
    }

    public async Task<ListDriversResponse> ListDriversAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var drivers = await db.CondutoresAutorizados
            .AsNoTracking()
            .Where(c => c.ProcessoId == processId)
            .OrderBy(c => c.Posicao)
            .ToListAsync(cancellationToken);

        var driverResponses = drivers.Select(d => new DriverResponse(
            d.Id,
            d.Nome,
            MaskCpf(d.Cpf),
            MaskCnh(d.CnhNumero),
            d.CnhValidade,
            d.Parentesco,
            d.CriadoEm,
            d.Posicao)).ToList();

        return new ListDriversResponse(driverResponses.Count, MaxAllowedDrivers, driverResponses);
    }

    public async Task DeleteDriverAsync(long userId, long processId, long driverId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var driver = await db.CondutoresAutorizados
            .FirstOrDefaultAsync(c => c.Id == driverId && c.ProcessoId == processId, cancellationToken)
            ?? throw AppException.NotFound("Condutor não encontrado.");

        var driverDocuments = await db.Documentos
            .AsNoTracking()
            .Where(d => d.ProcessoId == processId && d.CondutorAutorizadoId == driverId)
            .ToListAsync(cancellationToken);

        foreach (var document in driverDocuments)
        {
            storage.Delete(document.CaminhoArquivo);
        }

        db.CondutoresAutorizados.Remove(driver);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<ProcessProgressResponse> GetProcessProgressAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .Include(p => p.Usuario)
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var totalEtapas = await db.Etapas
            .AsNoTracking()
            .CountAsync(e => e.TipoPerfil == process.TipoPerfil, cancellationToken);

        var completedEtapas = await db.ProcessoEtapas
            .AsNoTracking()
            .CountAsync(pe => pe.ProcessoId == processId && pe.Status == StatusEtapa.VALIDATED, cancellationToken);

        var currentStep = completedEtapas + 1;
        if (totalEtapas == 0)
        {
            currentStep = 1;
        }
        else if (currentStep > totalEtapas)
        {
            currentStep = totalEtapas;
        }

        double progressPercentage = 0;
        if (totalEtapas > 0)
        {
            progressPercentage = Math.Round((completedEtapas * 100.0) / totalEtapas, 1);
        }

        return new ProcessProgressResponse(
            process.Id,
            process.TipoPerfil,
            process.Usuario.NomeCompleto,
            currentStep,
            process.Status,
            progressPercentage,
            process.AtualizadoEm);
    }

    public async Task<List<DocumentChecklistItemResponse>> GetDocumentChecklistAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var requiredDocuments = await db.EtapaDocumentos
            .AsNoTracking()
            .Include(ed => ed.TipoDocumento)
            .Include(ed => ed.Etapa)
            .Where(ed => ed.Etapa.TipoPerfil == process.TipoPerfil)
            .Select(ed => ed.TipoDocumento)
            .Distinct()
            .ToListAsync(cancellationToken);

        var uploadedDocuments = await db.Documentos
            .AsNoTracking()
            .Where(d => d.ProcessoId == processId)
            .ToListAsync(cancellationToken);

        var authorizedDrivers = await db.CondutoresAutorizados
            .AsNoTracking()
            .Where(c => c.ProcessoId == processId)
            .OrderBy(c => c.Posicao)
            .ToListAsync(cancellationToken);

        var now = DateOnly.FromDateTime(DateTime.UtcNow);
        var result = new List<DocumentChecklistItemResponse>();

        foreach (var tipoDocumento in requiredDocuments.OrderBy(t => t.Id))
        {
            if (tipoDocumento.Dono == DonoDocumento.DRIVER)
            {
                foreach (var driver in authorizedDrivers)
                {
                    var uploaded = uploadedDocuments.FirstOrDefault(d => d.TipoDocumentoId == tipoDocumento.Id && d.CondutorAutorizadoId == driver.Id);

                    string? alert = null;
                    DateOnly? expirationDate = null;
                    StatusDocumento? status = null;
                    bool isUploaded = uploaded is not null;
                    long? authorizedDriverId = driver.Id;

                    if (uploaded is not null)
                    {
                        status = uploaded.Status;
                        expirationDate = uploaded.DataValidade;
                        if (expirationDate.HasValue && uploaded.Status == StatusDocumento.VALID)
                        {
                            var days = expirationDate.Value.DayNumber - now.DayNumber;
                            if (days >= 0 && days <= ExpiringSoonDays)
                            {
                                alert = "EXPIRING_SOON";
                            }
                        }
                    }

                    result.Add(new DocumentChecklistItemResponse(
                        tipoDocumento.Codigo,
                        authorizedDriverId,
                        true,
                        isUploaded,
                        status,
                        expirationDate,
                        alert));
                }

                continue;
            }

            var holderUploaded = uploadedDocuments.FirstOrDefault(d => d.TipoDocumentoId == tipoDocumento.Id && d.CondutorAutorizadoId == null);

            string? holderAlert = null;
            DateOnly? holderExpirationDate = null;
            StatusDocumento? holderStatus = null;
            bool holderIsUploaded = holderUploaded is not null;

            if (holderUploaded is not null)
            {
                holderStatus = holderUploaded.Status;
                holderExpirationDate = holderUploaded.DataValidade;
                if (holderExpirationDate.HasValue && holderUploaded.Status == StatusDocumento.VALID)
                {
                    var days = holderExpirationDate.Value.DayNumber - now.DayNumber;
                    if (days >= 0 && days <= ExpiringSoonDays)
                    {
                        holderAlert = "EXPIRING_SOON";
                    }
                }
            }

            result.Add(new DocumentChecklistItemResponse(
                tipoDocumento.Codigo,
                null,
                true,
                holderIsUploaded,
                holderStatus,
                holderExpirationDate,
                holderAlert));
        }

        return result;
    }

    public async Task<List<DocumentItemResponse>> ListDocumentsAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var exists = await db.Processos
            .AsNoTracking()
            .AnyAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken);

        if (!exists)
        {
            throw AppException.NotFound("Processo não encontrado.");
        }

        var documents = await db.Documentos
            .AsNoTracking()
            .Include(d => d.TipoDocumento)
            .Include(d => d.CondutorAutorizado)
            .Where(d => d.ProcessoId == processId)
            .OrderByDescending(d => d.EnviadoEm)
            .ToListAsync(cancellationToken);

        return documents.Select(d => new DocumentItemResponse(
            d.Id,
            d.TipoDocumento.Codigo,
            d.CondutorAutorizadoId,
            d.CondutorAutorizado?.Posicao,
            d.NomeOriginal,
            d.TipoConteudo,
            d.TamanhoBytes,
            d.Status,
            d.DataEmissao,
            d.DataValidade,
            d.EnviadoEm)).ToList();
    }

    public async Task<DownloadedFileResult> DownloadDocumentAsync(long userId, long processId, long documentId, CancellationToken cancellationToken)
    {
        var exists = await db.Processos
            .AsNoTracking()
            .AnyAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken);

        if (!exists)
        {
            throw AppException.NotFound("Processo não encontrado.");
        }

        var document = await db.Documentos
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == documentId && d.ProcessoId == processId, cancellationToken)
            ?? throw AppException.NotFound("Documento não encontrado.");

        var fullPath = storage.ResolvePath(document.CaminhoArquivo);
        if (!File.Exists(fullPath))
        {
            throw AppException.NotFound("Arquivo do documento não encontrado.");
        }

        var content = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        return new DownloadedFileResult(content, document.TipoConteudo, document.NomeOriginal);
    }

    public async Task<DocumentValidationResponse> ValidateDocumentAsync(long userId, long processId, long documentId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var document = await db.Documentos
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == documentId && d.ProcessoId == processId, cancellationToken)
            ?? throw AppException.NotFound("Documento não encontrado.");

        var now = DateOnly.FromDateTime(DateTime.UtcNow);
        int? daysUntilExpiration = null;
        if (document.DataValidade.HasValue)
        {
            daysUntilExpiration = document.DataValidade.Value.DayNumber - now.DayNumber;
        }

        bool canAdvance = document.Status == StatusDocumento.VALID;
        if (daysUntilExpiration.HasValue && daysUntilExpiration.Value < 0)
        {
            canAdvance = false;
        }

        string message = document.Status switch
        {
            StatusDocumento.VALID when daysUntilExpiration.HasValue && daysUntilExpiration.Value < 0 => "Documento vencido.",
            StatusDocumento.VALID when daysUntilExpiration.HasValue && daysUntilExpiration.Value >= 0 && daysUntilExpiration.Value <= ExpiringSoonDays => "Documento aprovado, mas próximo do vencimento.",
            StatusDocumento.VALID => "Documento aprovado e dentro do prazo de validade.",
            StatusDocumento.EXPIRED => "Documento vencido.",
            StatusDocumento.REJECTED => "Documento rejeitado.",
            StatusDocumento.PENDING => "Documento pendente de validação.",
            _ => "Status do documento não disponível."
        };

        return new DocumentValidationResponse(
            document.Id,
            document.Status,
            canAdvance,
            daysUntilExpiration,
            message);
    }

    public async Task RemoveDocumentAsync(long userId, long processId, long documentId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var document = await db.Documentos
            .FirstOrDefaultAsync(d => d.Id == documentId && d.ProcessoId == processId, cancellationToken)
            ?? throw AppException.NotFound("Documento não encontrado.");

        storage.Delete(document.CaminhoArquivo);
        db.Documentos.Remove(document);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<UploadDocumentResponse> UploadDocumentAsync(long userId, long processId, UploadDocumentRequest request, IFormFile file, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        if (file is null || file.Length == 0)
        {
            throw AppException.Validation("Arquivo é obrigatório.");
        }

        if (file.Length > Documento.TamanhoMaximoBytes)
        {
            throw AppException.PayloadTooLarge("Arquivo acima do limite de 10 MB.");
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var allowedExtensions = new[] { ".pdf", ".jpg", ".jpeg", ".png" };
        if (!allowedExtensions.Contains(extension))
        {
            throw AppException.UnsupportedMediaType("Formato de arquivo não aceito.");
        }

        if (string.IsNullOrWhiteSpace(request.DocumentType))
        {
            throw AppException.Validation("Tipo de documento é obrigatório.");
        }

        var tipoDocumento = await db.TiposDocumento
            .FirstOrDefaultAsync(t => t.Codigo == request.DocumentType, cancellationToken)
            ?? throw AppException.Validation("Tipo de documento inválido.");

        long? authorizedDriverId = null;
        if (tipoDocumento.Dono == DonoDocumento.DRIVER)
        {
            if (request.AuthorizedDriverId.HasValue)
            {
                var driverExists = await db.CondutoresAutorizados
                    .AnyAsync(c => c.Id == request.AuthorizedDriverId.Value && c.ProcessoId == processId, cancellationToken);
                if (!driverExists)
                {
                    throw AppException.Validation("Condutor autorizado não encontrado.");
                }

                authorizedDriverId = request.AuthorizedDriverId.Value;
            }
            else if (request.DriverPosition.HasValue)
            {
                if (process.TipoPerfil != TipoPerfil.PCD_NON_DRIVER)
                {
                    throw AppException.Forbidden("Apenas perfis PCD não condutor podem enviar documentos de condutores autorizados.");
                }

                if (request.DriverPosition.Value < 1 || request.DriverPosition.Value > MaxAllowedDrivers)
                {
                    throw AppException.Validation("A posição do condutor deve ser entre 1 e 3.");
                }

                var driver = await db.CondutoresAutorizados
                    .FirstOrDefaultAsync(c => c.ProcessoId == processId && c.Posicao == request.DriverPosition.Value, cancellationToken);

                if (driver is null)
                {
                    driver = new CondutorAutorizado
                    {
                        ProcessoId = processId,
                        Posicao = request.DriverPosition.Value,
                        CriadoEm = DateTime.UtcNow,
                    };
                    db.CondutoresAutorizados.Add(driver);
                    await db.SaveChangesAsync(cancellationToken);
                }

                authorizedDriverId = driver.Id;
            }
            else
            {
                throw AppException.Validation("Condutor autorizado ou posição (1 a 3) é obrigatório para este documento.");
            }
        }

        DateOnly? expirationDate = request.ExpiresAt;
        if (!expirationDate.HasValue && request.IssuedAt.HasValue)
        {
            if (tipoDocumento.RegraValidade == RegraValidade.DAYS_FROM_ISSUE && tipoDocumento.ValidadeDias.HasValue)
            {
                expirationDate = request.IssuedAt.Value.AddDays(tipoDocumento.ValidadeDias.Value);
            }
        }

        var rootPath = Path.GetFullPath(options.Value.Storage.RootPath);
        Directory.CreateDirectory(rootPath);
        var fileName = $"{Guid.NewGuid()}{extension}";
        var relativePath = fileName;
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath));

        await using (var stream = new FileStream(fullPath, FileMode.CreateNew))
        {
            await file.CopyToAsync(stream, cancellationToken);
        }

        var existing = await db.Documentos
            .FirstOrDefaultAsync(
                d => d.ProcessoId == processId
                    && d.TipoDocumentoId == tipoDocumento.Id
                    && d.CondutorAutorizadoId == authorizedDriverId,
                cancellationToken);

        if (existing is not null)
        {
            storage.Delete(existing.CaminhoArquivo);
            db.Documentos.Remove(existing);
        }

        var contentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            _ => "image/jpeg",
        };

        var now = DateTime.UtcNow;
        var document = new Documento
        {
            ProcessoId = processId,
            CondutorAutorizadoId = authorizedDriverId,
            TipoDocumentoId = tipoDocumento.Id,
            Status = StatusDocumento.VALID,
            DataEmissao = request.IssuedAt,
            DataValidade = expirationDate,
            CaminhoArquivo = relativePath,
            NomeOriginal = Path.GetFileName(file.FileName),
            TipoConteudo = contentType,
            TamanhoBytes = (int)Math.Min(file.Length, int.MaxValue),
            EnviadoEm = now,
        };

        db.Documentos.Add(document);
        if (process.Status == StatusProcesso.DRAFT)
        {
            process.Status = StatusProcesso.IN_PROGRESS;
        }
        process.AtualizadoEm = now;
        await db.SaveChangesAsync(cancellationToken);

        return new UploadDocumentResponse(
            document.Id,
            tipoDocumento.Codigo,
            document.Status,
            document.DataValidade,
            document.EnviadoEm);
    }

    public async Task<StepGuidanceResponse> GetStepGuidanceAsync(long userId, long processId, short stepNumber, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var etapa = await db.Etapas
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.TipoPerfil == process.TipoPerfil && e.Ordem == stepNumber, cancellationToken)
            ?? throw AppException.NotFound("Etapa não encontrada.");

        string? notice = etapa.Ordem == 1 && process.AceiteZeroKmEm != default
            ? "Esta solicitação vale exclusivamente para veículos novos (0 km)."
            : null;

        return new StepGuidanceResponse(
            etapa.Ordem,
            etapa.Titulo,
            etapa.Orgao,
            etapa.ExplicacaoSimplificada,
            Array.Empty<string>(),
            notice);
    }

    public async Task<StepDataResponse> GetStepDataAsync(long userId, long processId, short stepNumber, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var etapaExists = await db.Etapas
            .AsNoTracking()
            .AnyAsync(e => e.TipoPerfil == process.TipoPerfil && e.Ordem == stepNumber, cancellationToken);

        if (!etapaExists)
        {
            throw AppException.NotFound("Etapa não encontrada.");
        }

        var fields = new List<StepFieldResponse>();

        if (stepNumber == 3 && process.TipoPerfil == TipoPerfil.PCD_DRIVER)
        {
            fields.Add(new StepFieldResponse("cnh.number", "Número da CNH", "TEXT", false, process.CnhNumero));
            fields.Add(new StepFieldResponse("cnh.expiresAt", "Validade da CNH", "DATE", false, process.CnhValidade));
            fields.Add(new StepFieldResponse("cnh.hasRestriction", "Possui restrição na CNH", "BOOLEAN", false, process.CnhPossuiRestricao));
        }
        else if (stepNumber == 6)
        {
            fields.Add(new StepFieldResponse("vehicle.model", "Modelo do veículo", "TEXT", true, process.VeiculoModelo));
            fields.Add(new StepFieldResponse("vehicle.value", "Valor do veículo", "NUMBER", false, process.VeiculoValor));
            fields.Add(new StepFieldResponse("vehicle.expectedPurchaseDate", "Data prevista da compra", "DATE", false, process.DataPrevistaCompra));
            fields.Add(new StepFieldResponse("vehicle.lastExemptPurchaseDate", "Data da última compra isenta", "DATE", false, process.DataUltimaCompraIsenta));
        }

        return new StepDataResponse(stepNumber, fields);
    }

    public async Task<SaveStepDataResponse> SaveStepDataAsync(long userId, long processId, short stepNumber, SaveStepDataRequest request, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var etapa = await db.Etapas
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.TipoPerfil == process.TipoPerfil && e.Ordem == stepNumber, cancellationToken)
            ?? throw AppException.NotFound("Etapa não encontrada.");

        if (request.Values is not null)
        {
            foreach (var (key, value) in request.Values)
            {
                switch (key)
                {
                    case "vehicle.model":
                        var model = ReadString(value);
                        if (model is not null && model.Length > 100)
                        {
                            throw AppException.Validation("O modelo do veículo precisa ter no máximo 100 caracteres.");
                        }
                        process.VeiculoModelo = model;
                        break;

                    case "vehicle.value":
                        var valor = ReadDecimal(value, "Valor do veículo inválido.");
                        if (valor.HasValue && valor.Value <= 0)
                        {
                            throw AppException.Validation("O valor do veículo deve ser maior que zero.");
                        }
                        process.VeiculoValor = valor;
                        break;

                    case "vehicle.expectedPurchaseDate":
                        process.DataPrevistaCompra = ReadDateOnly(value, "Data prevista da compra inválida.");
                        break;

                    case "vehicle.lastExemptPurchaseDate":
                        process.DataUltimaCompraIsenta = ReadDateOnly(value, "Data da última compra isenta inválida.");
                        break;

                    case "cnh.number":
                        if (process.TipoPerfil != TipoPerfil.PCD_DRIVER)
                        {
                            throw AppException.Validation("Apenas perfis PCD condutor podem informar dados da CNH.");
                        }
                        var cnhTexto = ReadString(value);
                        if (cnhTexto is null)
                        {
                            process.CnhNumero = null;
                        }
                        else if (CnhAttribute.Value.TryNormalize(cnhTexto, out var cnhNormalizada))
                        {
                            process.CnhNumero = cnhNormalizada;
                        }
                        else
                        {
                            throw AppException.Validation("CNH inválida.");
                        }
                        break;

                    case "cnh.expiresAt":
                        if (process.TipoPerfil != TipoPerfil.PCD_DRIVER)
                        {
                            throw AppException.Validation("Apenas perfis PCD condutor podem informar dados da CNH.");
                        }
                        process.CnhValidade = ReadDateOnly(value, "Data de validade da CNH inválida.");
                        break;

                    case "cnh.hasRestriction":
                        if (process.TipoPerfil != TipoPerfil.PCD_DRIVER)
                        {
                            throw AppException.Validation("Apenas perfis PCD condutor podem informar dados da CNH.");
                        }
                        process.CnhPossuiRestricao = ReadBool(value, "Valor inválido para restrição da CNH.");
                        break;

                    default:
                        throw AppException.Validation($"Campo inválido: {key}.");
                }
            }
        }

        var now = DateTime.UtcNow;
        var processoEtapa = await db.ProcessoEtapas
            .FirstOrDefaultAsync(pe => pe.ProcessoId == processId && pe.EtapaId == etapa.Id, cancellationToken);

        if (processoEtapa is null)
        {
            db.ProcessoEtapas.Add(new ProcessoEtapa
            {
                ProcessoId = processId,
                EtapaId = etapa.Id,
                Status = StatusEtapa.IN_PROGRESS,
                AtualizadoEm = now,
            });
        }
        else
        {
            processoEtapa.AtualizadoEm = now;
        }

        if (process.Status == StatusProcesso.DRAFT)
        {
            process.Status = StatusProcesso.IN_PROGRESS;
        }

        process.AtualizadoEm = now;
        await db.SaveChangesAsync(cancellationToken);

        return new SaveStepDataResponse(processId, stepNumber, now);
    }

    public async Task<StepValidationResponse> ValidateStepAsync(long userId, long processId, short stepNumber, CancellationToken cancellationToken, bool financed = false)
    {
        var process = await db.Processos
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var etapa = await db.Etapas
            .AsNoTracking()
            .Include(e => e.DocumentosExigidos)
                .ThenInclude(ed => ed.TipoDocumento)
            .FirstOrDefaultAsync(e => e.TipoPerfil == process.TipoPerfil && e.Ordem == stepNumber, cancellationToken)
            ?? throw AppException.NotFound("Etapa não encontrada.");

        var validationErrors = new List<StepValidationError>();
        var now = DateOnly.FromDateTime(DateTime.UtcNow);

        var requiredDocuments = etapa.DocumentosExigidos;
        if (requiredDocuments.Count > 0)
        {
            var uploadedDocuments = await db.Documentos
                .AsNoTracking()
                .Where(d => d.ProcessoId == processId)
                .ToListAsync(cancellationToken);

            var authorizedDrivers = await db.CondutoresAutorizados
                .AsNoTracking()
                .Where(c => c.ProcessoId == processId)
                .ToListAsync(cancellationToken);

            foreach (var etapaDocumento in requiredDocuments)
            {
                var tipoDocumento = etapaDocumento.TipoDocumento;

                if (financed && tipoDocumento.Codigo == "FINANCIAL_DECLARATION")
                {
                    continue;
                }

                if (tipoDocumento.Dono == DonoDocumento.DRIVER)
                {
                    if (authorizedDrivers.Count == 0)
                    {
                        validationErrors.Add(new StepValidationError(
                            "DOCUMENT_MISSING",
                            null,
                            null,
                            "Documento obrigatório do condutor autorizado não enviado."));
                        continue;
                    }

                    foreach (var driver in authorizedDrivers)
                    {
                        var uploaded = uploadedDocuments.FirstOrDefault(d => d.TipoDocumentoId == tipoDocumento.Id && d.CondutorAutorizadoId == driver.Id);
                        if (uploaded is null)
                        {
                            validationErrors.Add(new StepValidationError(
                                "DOCUMENT_MISSING",
                                null,
                                null,
                                "Documento obrigatório do condutor autorizado não enviado."));
                            continue;
                        }

                        if (uploaded.Status == StatusDocumento.REJECTED)
                        {
                            validationErrors.Add(new StepValidationError(
                                "DOCUMENT_REJECTED",
                                null,
                                uploaded.Id,
                                "Documento rejeitado."));
                            continue;
                        }

                        if (uploaded.Status == StatusDocumento.EXPIRED || (uploaded.DataValidade.HasValue && uploaded.DataValidade.Value < now))
                        {
                            validationErrors.Add(new StepValidationError(
                                "DOCUMENT_EXPIRED",
                                null,
                                uploaded.Id,
                                "Documento vencido."));
                        }
                    }
                }
                else
                {
                    var uploaded = uploadedDocuments.FirstOrDefault(d => d.TipoDocumentoId == tipoDocumento.Id && d.CondutorAutorizadoId == null);
                    if (uploaded is null)
                    {
                        validationErrors.Add(new StepValidationError(
                            "DOCUMENT_MISSING",
                            null,
                            null,
                            "Documento obrigatório não enviado."));
                        continue;
                    }

                    if (uploaded.Status == StatusDocumento.REJECTED)
                    {
                        validationErrors.Add(new StepValidationError(
                            "DOCUMENT_REJECTED",
                            null,
                            uploaded.Id,
                            "Documento rejeitado."));
                        continue;
                    }

                    if (uploaded.Status == StatusDocumento.EXPIRED || (uploaded.DataValidade.HasValue && uploaded.DataValidade.Value < now))
                    {
                        validationErrors.Add(new StepValidationError(
                            "DOCUMENT_EXPIRED",
                            null,
                            uploaded.Id,
                            "Documento vencido."));
                    }
                }
            }
        }

        if (stepNumber == 6)
        {
            if (string.IsNullOrWhiteSpace(process.VeiculoModelo))
            {
                validationErrors.Add(new StepValidationError(
                    "REQUIRED_FIELD_MISSING",
                    "vehicle.model",
                    null,
                    "Campo obrigatório."));
            }
        }

        if (validationErrors.Count > 0)
        {
            return new StepValidationResponse(
                stepNumber,
                false,
                null,
                process.Status,
                validationErrors);
        }

        var processoEtapa = await db.ProcessoEtapas
            .FirstOrDefaultAsync(pe => pe.ProcessoId == processId && pe.EtapaId == etapa.Id, cancellationToken);

        if (processoEtapa is null)
        {
            processoEtapa = new ProcessoEtapa
            {
                ProcessoId = processId,
                EtapaId = etapa.Id,
                Status = StatusEtapa.VALIDATED,
                ValidadaEm = DateTime.UtcNow,
                AtualizadoEm = DateTime.UtcNow,
            };
            db.ProcessoEtapas.Add(processoEtapa);
        }
        else
        {
            processoEtapa.Status = StatusEtapa.VALIDATED;
            processoEtapa.ValidadaEm = DateTime.UtcNow;
            processoEtapa.AtualizadoEm = DateTime.UtcNow;
        }

        if (process.Status == StatusProcesso.DRAFT)
        {
            process.Status = StatusProcesso.IN_PROGRESS;
        }

        process.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var totalEtapas = await db.Etapas
            .CountAsync(e => e.TipoPerfil == process.TipoPerfil, cancellationToken);

        var validatedCount = await db.ProcessoEtapas
            .CountAsync(pe => pe.ProcessoId == processId && pe.Status == StatusEtapa.VALIDATED, cancellationToken);

        short? nextStep = validatedCount < totalEtapas
            ? (short)(validatedCount + 1)
            : null;

        return new StepValidationResponse(
            stepNumber,
            true,
            nextStep,
            process.Status,
            Array.Empty<StepValidationError>());
    }

    public async Task<List<AgencyStatusResponse>> GetAgenciesAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var etapas = await db.Etapas
            .AsNoTracking()
            .Where(e => e.TipoPerfil == process.TipoPerfil && e.Orgao != null)
            .OrderBy(e => e.Ordem)
            .ToListAsync(cancellationToken);

        var processoEtapas = await db.ProcessoEtapas
            .AsNoTracking()
            .Where(pe => pe.ProcessoId == processId)
            .ToDictionaryAsync(pe => pe.EtapaId, pe => pe.Status, cancellationToken);

        var result = new List<AgencyStatusResponse>();
        foreach (var grupo in etapas.GroupBy(e => e.Orgao!.Value))
        {
            var statuses = grupo
                .Select(e => processoEtapas.TryGetValue(e.Id, out var st) ? st : StatusEtapa.LOCKED)
                .ToList();

            string status;
            if (statuses.All(s => s == StatusEtapa.VALIDATED))
            {
                status = "COMPLETED";
            }
            else if (statuses.Any(s => s == StatusEtapa.VALIDATED || s == StatusEtapa.IN_PROGRESS))
            {
                status = "IN_PROGRESS";
            }
            else
            {
                status = "PENDING";
            }

            result.Add(new AgencyStatusResponse(grupo.Key, status, grupo.First().Titulo));
        }

        return result;
    }

    public async Task<ProcessReviewResponse> GetReviewAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var process = await db.Processos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var pendingItems = new List<string>();
        var isDataComplete = !string.IsNullOrWhiteSpace(process.VeiculoModelo);
        if (!isDataComplete)
        {
            pendingItems.Add("Dados do veículo não informados.");
        }

        var requiredDocuments = await db.EtapaDocumentos
            .AsNoTracking()
            .Include(ed => ed.TipoDocumento)
            .Include(ed => ed.Etapa)
            .Where(ed => ed.Etapa.TipoPerfil == process.TipoPerfil)
            .Select(ed => ed.TipoDocumento)
            .Distinct()
            .ToListAsync(cancellationToken);

        var uploadedDocuments = await db.Documentos
            .AsNoTracking()
            .Include(d => d.TipoDocumento)
            .Where(d => d.ProcessoId == processId)
            .ToListAsync(cancellationToken);

        var drivers = await db.CondutoresAutorizados
            .AsNoTracking()
            .Where(c => c.ProcessoId == processId)
            .OrderBy(c => c.Posicao)
            .ToListAsync(cancellationToken);

        var now = DateOnly.FromDateTime(DateTime.UtcNow);
        var areDocumentsValid = true;

        foreach (var tipo in requiredDocuments)
        {
            if (tipo.Dono == DonoDocumento.DRIVER)
            {
                if (drivers.Count == 0)
                {
                    areDocumentsValid = false;
                    pendingItems.Add($"{tipo.Nome} pendente.");
                    continue;
                }

                foreach (var driver in drivers)
                {
                    var doc = uploadedDocuments.FirstOrDefault(d => d.TipoDocumentoId == tipo.Id && d.CondutorAutorizadoId == driver.Id);
                    if (doc is null)
                    {
                        areDocumentsValid = false;
                        pendingItems.Add($"{tipo.Nome} do condutor {driver.Posicao} não enviado.");
                    }
                    else if (doc.Status == StatusDocumento.REJECTED)
                    {
                        areDocumentsValid = false;
                        pendingItems.Add($"{tipo.Nome} do condutor {driver.Posicao} rejeitado.");
                    }
                    else if (doc.Status == StatusDocumento.EXPIRED || (doc.DataValidade.HasValue && doc.DataValidade.Value < now))
                    {
                        areDocumentsValid = false;
                        pendingItems.Add($"{tipo.Nome} do condutor {driver.Posicao} vencido.");
                    }
                }
            }
            else
            {
                var doc = uploadedDocuments.FirstOrDefault(d => d.TipoDocumentoId == tipo.Id && d.CondutorAutorizadoId == null);
                if (doc is null)
                {
                    areDocumentsValid = false;
                    pendingItems.Add($"{tipo.Nome} não enviado.");
                }
                else if (doc.Status == StatusDocumento.REJECTED)
                {
                    areDocumentsValid = false;
                    pendingItems.Add($"{tipo.Nome} rejeitado.");
                }
                else if (doc.Status == StatusDocumento.EXPIRED || (doc.DataValidade.HasValue && doc.DataValidade.Value < now))
                {
                    areDocumentsValid = false;
                    pendingItems.Add($"{tipo.Nome} vencido.");
                }
            }
        }

        foreach (var doc in uploadedDocuments)
        {
            if (doc.Status == StatusDocumento.REJECTED)
            {
                areDocumentsValid = false;
                var msg = $"{doc.TipoDocumento.Nome} rejeitado.";
                if (!pendingItems.Contains(msg)) pendingItems.Add(msg);
            }
            else if (doc.Status == StatusDocumento.EXPIRED || (doc.DataValidade.HasValue && doc.DataValidade.Value < now))
            {
                areDocumentsValid = false;
                var msg = $"{doc.TipoDocumento.Nome} vencido.";
                if (!pendingItems.Contains(msg)) pendingItems.Add(msg);
            }
        }

        return new ProcessReviewResponse(
            processId,
            isDataComplete,
            areDocumentsValid,
            isDataComplete && areDocumentsValid,
            pendingItems);
    }

    public async Task<DossierResponse> GenerateDossierAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var review = await GetReviewAsync(userId, processId, cancellationToken);
        if (!review.CanConclude)
        {
            throw AppException.Conflict("Existem pendências no processo. Resolva todas as pendências antes de gerar o dossiê.");
        }

        var process = await db.Processos
            .Include(p => p.Usuario)
            .FirstOrDefaultAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken)
            ?? throw AppException.NotFound("Processo não encontrado.");

        var documents = await db.Documentos
            .AsNoTracking()
            .Include(d => d.TipoDocumento)
            .Where(d => d.ProcessoId == processId)
            .OrderBy(d => d.EnviadoEm)
            .ToListAsync(cancellationToken);

        var rootPath = Path.GetFullPath(options.Value.Storage.RootPath);
        var dossiesDir = Path.Combine(rootPath, "dossies");
        Directory.CreateDirectory(dossiesDir);

        var relativePath = Path.Combine("dossies", $"{Guid.NewGuid()}.zip");
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath));

        using (var zipStream = new FileStream(fullPath, FileMode.CreateNew))
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
        {
            var summaryEntry = archive.CreateEntry("resumo.txt");
            await using (var writer = new StreamWriter(summaryEntry.Open(), Encoding.UTF8))
            {
                await writer.WriteLineAsync($"Processo #{process.Id}");
                await writer.WriteLineAsync($"Titular: {process.Usuario.NomeCompleto}");
                await writer.WriteLineAsync($"Perfil: {process.TipoPerfil}");
                await writer.WriteLineAsync($"Deficiência: {process.TipoDeficiencia}");
                if (!string.IsNullOrWhiteSpace(process.VeiculoModelo))
                {
                    await writer.WriteLineAsync($"Veículo: {process.VeiculoModelo}");
                }
                if (process.VeiculoValor.HasValue)
                {
                    await writer.WriteLineAsync($"Valor: R$ {process.VeiculoValor.Value:F2}");
                }
                await writer.WriteLineAsync($"Total de documentos: {documents.Count}");
            }

            for (var i = 0; i < documents.Count; i++)
            {
                var doc = documents[i];
                var docPath = storage.ResolvePath(doc.CaminhoArquivo);
                if (!File.Exists(docPath))
                {
                    continue;
                }

                var entryName = $"{i + 1:00}_{doc.TipoDocumento.Codigo}_{Path.GetFileName(doc.NomeOriginal)}";
                var entry = archive.CreateEntry(entryName);
                await using var entryStream = entry.Open();
                await using var fileStream = File.OpenRead(docPath);
                await fileStream.CopyToAsync(entryStream, cancellationToken);
            }
        }

        var now = DateTime.UtcNow;
        var existingDossier = await db.Dossies
            .FirstOrDefaultAsync(d => d.ProcessoId == processId, cancellationToken);

        Dossie dossier;
        if (existingDossier is not null)
        {
            storage.Delete(existingDossier.CaminhoArquivo);
            existingDossier.Status = StatusDossie.GENERATED;
            existingDossier.CaminhoArquivo = relativePath;
            existingDossier.TotalDocumentos = documents.Count;
            existingDossier.GeradoEm = now;
            dossier = existingDossier;
        }
        else
        {
            dossier = new Dossie
            {
                ProcessoId = processId,
                Status = StatusDossie.GENERATED,
                CaminhoArquivo = relativePath,
                TotalDocumentos = documents.Count,
                GeradoEm = now,
            };
            db.Dossies.Add(dossier);
        }

        process.Status = StatusProcesso.COMPLETED;
        process.ConcluidoEm = now;
        process.AtualizadoEm = now;
        await db.SaveChangesAsync(cancellationToken);

        return new DossierResponse(
            dossier.Id,
            processId,
            $"/api/processes/{processId}/dossier/download",
            dossier.Status,
            dossier.GeradoEm,
            dossier.TotalDocumentos);
    }

    public async Task<DownloadedFileResult> DownloadDossierAsync(long userId, long processId, CancellationToken cancellationToken)
    {
        var exists = await db.Processos
            .AsNoTracking()
            .AnyAsync(p => p.Id == processId && p.UsuarioId == userId, cancellationToken);

        if (!exists)
        {
            throw AppException.NotFound("Processo não encontrado.");
        }

        var dossier = await db.Dossies
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.ProcessoId == processId, cancellationToken)
            ?? throw AppException.NotFound("Dossiê ainda não gerado.");

        var fullPath = storage.ResolvePath(dossier.CaminhoArquivo);
        if (!File.Exists(fullPath))
        {
            throw AppException.NotFound("Arquivo do dossiê não encontrado.");
        }

        var content = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        return new DownloadedFileResult(content, "application/zip", $"dossie_processo_{processId}.zip");
    }

    private static string? ReadString(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static decimal? ReadDecimal(JsonElement value, string errorMessage)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        throw AppException.Validation(errorMessage);
    }

    private static DateOnly? ReadDateOnly(JsonElement value, string errorMessage)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return parsed;
            }
        }

        throw AppException.Validation(errorMessage);
    }

    private static bool? ReadBool(JsonElement value, string errorMessage)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.True)
        {
            return true;
        }

        if (value.ValueKind == JsonValueKind.False)
        {
            return false;
        }

        throw AppException.Validation(errorMessage);
    }

    private static string? MaskCpf(string? cpf)
    {
        if (string.IsNullOrEmpty(cpf))
        {
            return null;
        }

        if (cpf.Length < 11)
        {
            return cpf;
        }

        return $"***.{cpf.Substring(3, 3)}.{cpf.Substring(6, 3)}-**";
    }

    private static string? MaskCnh(string? cnh)
    {
        if (string.IsNullOrEmpty(cnh))
        {
            return null;
        }

        if (cnh.Length < 11)
        {
            return cnh;
        }

        return $"*****{cnh.Substring(5, 6)}";
    }
}
