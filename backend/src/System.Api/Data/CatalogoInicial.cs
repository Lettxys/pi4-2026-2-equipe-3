using Microsoft.EntityFrameworkCore;
using System.Api.Models;
using System.Api.Models.Enums;

namespace System.Api.Data;

public static class CatalogoInicial
{
    public static async Task EnsureAsync(AppDbContext db)
    {
        var tiposPadrao = new[]
        {
            new TipoDocumento { Codigo = "MEDICAL_REPORT_IPI", Nome = "Laudo médico para o IPI", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.DAYS_FROM_ISSUE, ValidadeDias = 365 },
            new TipoDocumento { Codigo = "MEDICAL_REPORT_ICMS", Nome = "Laudo médico para o ICMS e o IPVA", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.DAYS_FROM_ISSUE, ValidadeDias = 365 },
            new TipoDocumento { Codigo = "ID_CARD", Nome = "RG ou CIN", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "CPF", Nome = "CPF", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "PROOF_OF_ADDRESS", Nome = "Comprovante de residência", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.DAYS_FROM_ISSUE, ValidadeDias = 90 },
            new TipoDocumento { Codigo = "FINANCIAL_DECLARATION", Nome = "Declaração de disponibilidade financeira", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "SPECIAL_DRIVER_LICENSE", Nome = "CNH especial com restrições", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.PRINTED_EXPIRY },
            new TipoDocumento { Codigo = "DRIVER_LICENSE", Nome = "CNH do condutor autorizado", Dono = DonoDocumento.DRIVER, RegraValidade = RegraValidade.PRINTED_EXPIRY },
            new TipoDocumento { Codigo = "IPI_AUTHORIZATION", Nome = "Autorização de isenção do IPI", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.DAYS_FROM_ISSUE, ValidadeDias = 270 },
            new TipoDocumento { Codigo = "ICMS_AUTHORIZATION", Nome = "Autorização de isenção do ICMS", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.DAYS_FROM_ISSUE, ValidadeDias = 270 },
            new TipoDocumento { Codigo = "DRIVER_ID_CARD", Nome = "RG do condutor autorizado", Dono = DonoDocumento.DRIVER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "AUDIOGRAM", Nome = "Audiograma", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "REPRESENTATIVE_ID", Nome = "Identidade do representante legal", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "REPRESENTATION_PROOF", Nome = "Comprovante de representação legal", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "POLICE_REPORT", Nome = "Boletim de ocorrência", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "VEHICLE_WRITEOFF", Nome = "Comprovante de baixa do veículo", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
            new TipoDocumento { Codigo = "VEHICLE_PROPOSAL", Nome = "Proposta do veículo", Dono = DonoDocumento.HOLDER, RegraValidade = RegraValidade.NONE },
        };

        var codigosExistentes = await db.TiposDocumento
            .Select(t => t.Codigo)
            .ToListAsync();

        var faltantes = tiposPadrao.Where(t => !codigosExistentes.Contains(t.Codigo)).ToList();
        if (faltantes.Count > 0)
        {
            db.TiposDocumento.AddRange(faltantes);
            await db.SaveChangesAsync();
        }

        if (await db.Etapas.AnyAsync())
        {
            return;
        }

        var tipos = await db.TiposDocumento.ToDictionaryAsync(t => t.Codigo, t => t.Id);

        var etapas = new List<Etapa>
        {
            new() { TipoPerfil = TipoPerfil.PCD_DRIVER, Ordem = 1, Titulo = "Documentos Pessoais", ExplicacaoSimplificada = "Envie seu RG ou CIN, seu CPF e um comprovante de residência com no máximo 3 meses." },
            new() { TipoPerfil = TipoPerfil.PCD_DRIVER, Ordem = 2, Titulo = "Obtenção do Laudo Médico", Orgao = Orgao.CLINIC, ExplicacaoSimplificada = "Envie o laudo médico para o IPI e o laudo para o ICMS e IPVA." },
            new() { TipoPerfil = TipoPerfil.PCD_DRIVER, Ordem = 3, Titulo = "CNH Especial com Restrição", Orgao = Orgao.DETRAN, ExplicacaoSimplificada = "Envie sua CNH especial com as restrições e adaptações do seu caso." },
            new() { TipoPerfil = TipoPerfil.PCD_DRIVER, Ordem = 4, Titulo = "Solicitação de Isenção de IPI e ICMS", Orgao = Orgao.RECEITA_FEDERAL, ExplicacaoSimplificada = "Envie as autorizações de isenção quando os pedidos forem aprovados." },
            new() { TipoPerfil = TipoPerfil.PCD_DRIVER, Ordem = 5, Titulo = "Renda e acesso gov.br", Orgao = Orgao.SEFAZ, ExplicacaoSimplificada = "Envie a declaração de disponibilidade financeira (dispensada em caso de financiamento)." },
            new() { TipoPerfil = TipoPerfil.PCD_DRIVER, Ordem = 6, Titulo = "Dados do veículo e faturamento", Orgao = Orgao.DEALERSHIP, ExplicacaoSimplificada = "Informe o modelo e o valor do veículo 0 km dentro do limite legal." },

            new() { TipoPerfil = TipoPerfil.PCD_NON_DRIVER, Ordem = 1, Titulo = "Documentos Pessoais", ExplicacaoSimplificada = "Envie seu RG ou CIN, seu CPF e um comprovante de residência com no máximo 3 meses." },
            new() { TipoPerfil = TipoPerfil.PCD_NON_DRIVER, Ordem = 2, Titulo = "Obtenção do Laudo Médico", Orgao = Orgao.CLINIC, ExplicacaoSimplificada = "Envie o laudo médico para o IPI e o laudo para o ICMS e IPVA." },
            new() { TipoPerfil = TipoPerfil.PCD_NON_DRIVER, Ordem = 3, Titulo = "Indicação de Condutores", ExplicacaoSimplificada = "Envie os documentos de até 3 condutores autorizados." },
            new() { TipoPerfil = TipoPerfil.PCD_NON_DRIVER, Ordem = 4, Titulo = "Solicitação de Isenção de IPI e ICMS", Orgao = Orgao.RECEITA_FEDERAL, ExplicacaoSimplificada = "Envie as autorizações de isenção quando os pedidos forem aprovados." },
            new() { TipoPerfil = TipoPerfil.PCD_NON_DRIVER, Ordem = 5, Titulo = "Renda e acesso gov.br", Orgao = Orgao.SEFAZ, ExplicacaoSimplificada = "Envie a declaração de disponibilidade financeira (dispensada em caso de financiamento)." },
            new() { TipoPerfil = TipoPerfil.PCD_NON_DRIVER, Ordem = 6, Titulo = "Dados do veículo e faturamento", Orgao = Orgao.DEALERSHIP, ExplicacaoSimplificada = "Informe o modelo e o valor do veículo 0 km dentro do limite legal." },
        };

        db.Etapas.AddRange(etapas);
        await db.SaveChangesAsync();

        var etapasPorPerfil = etapas.ToDictionary(e => (e.TipoPerfil, e.Ordem), e => e.Id);

        db.EtapaDocumentos.AddRange(
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_DRIVER, 1)], TipoDocumentoId = tipos["ID_CARD"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_DRIVER, 1)], TipoDocumentoId = tipos["CPF"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_DRIVER, 1)], TipoDocumentoId = tipos["PROOF_OF_ADDRESS"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_DRIVER, 2)], TipoDocumentoId = tipos["MEDICAL_REPORT_IPI"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_DRIVER, 2)], TipoDocumentoId = tipos["MEDICAL_REPORT_ICMS"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_DRIVER, 3)], TipoDocumentoId = tipos["SPECIAL_DRIVER_LICENSE"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_DRIVER, 5)], TipoDocumentoId = tipos["FINANCIAL_DECLARATION"] },

            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_NON_DRIVER, 1)], TipoDocumentoId = tipos["ID_CARD"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_NON_DRIVER, 1)], TipoDocumentoId = tipos["CPF"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_NON_DRIVER, 1)], TipoDocumentoId = tipos["PROOF_OF_ADDRESS"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_NON_DRIVER, 2)], TipoDocumentoId = tipos["MEDICAL_REPORT_IPI"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_NON_DRIVER, 2)], TipoDocumentoId = tipos["MEDICAL_REPORT_ICMS"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_NON_DRIVER, 3)], TipoDocumentoId = tipos["DRIVER_LICENSE"] },
            new EtapaDocumento { EtapaId = etapasPorPerfil[(TipoPerfil.PCD_NON_DRIVER, 5)], TipoDocumentoId = tipos["FINANCIAL_DECLARATION"] }
        );

        await db.SaveChangesAsync();
    }
}
