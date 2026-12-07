using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Npgsql;
using System.Api.Configuration;
using System.Api.DTO.Auth;
using System.Api.DTO.Common;
using System.Api.Interfaces;
using System.Api.Models;
using System.Api.Security;

namespace System.Api.Services;

public sealed class AuthService(
    IUsuarioRepository usuarios,
    ITokenRedefinicaoSenhaRepository tokensRedefinicaoSenha,
    ITokenRevogadoRepository tokensRevogados,
    IProcessoRepository processos,
    IDocumentoRepository documentos,
    IDossieRepository dossies,
    ICondutorAutorizadoRepository condutores,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    IRefreshTokenStore refreshTokenStore,
    IEmailSender emailSender,
    IStorage storage,
    IDistributedCache cache,
    IOptions<AppOptions> options,
    ILogger<AuthService> logger) : IAuthService
{
    private const int VerificationCodeLength = 6;
    private const string VerificationCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const string VerificationCodeKeyPrefix = "verification:code:";
    private const string VerificationCodeLimitKeyPrefix = "verification:limit:";
    private const string ResetTokenKeyPrefix = "reset:token:";
    private const string ProfileEmailCodeKeyPrefix = "profile:email:code:";
    private const string ProfileEmailLimitKeyPrefix = "profile:email:limit:";

    private static readonly TimeSpan VerificationCodeLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan VerificationCodeRequestInterval = TimeSpan.FromSeconds(30);

    private TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(options.Value.Jwt.RefreshExpiresInDays);

    private TimeSpan ResetTokenLifetime => TimeSpan.FromMinutes(options.Value.PasswordReset.TokenExpiresInMinutes);

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var cpf = NormalizeCpf(request.Cpf);

        if (await usuarios.EmailExistsAsync(email, cancellationToken))
        {
            throw AppException.Conflict("Já existe uma conta cadastrada com este e-mail.");
        }

        if (await usuarios.CpfExistsAsync(cpf, cancellationToken))
        {
            throw AppException.Conflict("Já existe uma conta cadastrada com este CPF.");
        }

        var now = DateTime.UtcNow;
        var user = new Usuario
        {
            NomeCompleto = request.FullName.Trim(),
            Cpf = cpf,
            Email = email,
            Telefone = NormalizePhone(request.Phone),
            SenhaHash = passwordHasher.Hash(request.Password),
            Papel = Models.Enums.Papel.USER,
            CriadoEm = now,
            AtualizadoEm = now,
        };

        usuarios.Add(user);

        try
        {
            await usuarios.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" })
        {
            throw AppException.Conflict("Já existe uma conta cadastrada com este e-mail ou CPF.");
        }

        return new RegisterResponse(user.Id, user.NomeCompleto, user.Email!, now);
    }

    public async Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await usuarios.GetByEmailAsync(email, cancellationToken);

        if (user is null
            || string.IsNullOrEmpty(user.SenhaHash)
            || !passwordHasher.Verify(request.Password, user.SenhaHash))
        {
            throw AppException.Unauthorized("Credenciais inválidas.");
        }

        if (user.AnonimizadoEm is not null)
        {
            throw AppException.Unauthorized("Credenciais inválidas.");
        }

        var (token, _) = tokenService.Generate(user);
        var process = await processos.GetInProgressAsync(user.Id, cancellationToken);
        var refreshToken = await IssueRefreshTokenAsync(user.Id, Guid.NewGuid().ToString("N"), cancellationToken);

        var response = new LoginResponse(
            "Bearer",
            token,
            options.Value.Jwt.ExpiresInMinutes * 60,
            user.Id,
            user.NomeCompleto,
            user.Email!,
            process?.TipoPerfil,
            process?.Id);

        return new AuthSession(response, refreshToken.Token, refreshToken.ExpiresAt);
    }

    public async Task<AuthSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var claims = tokenService.ValidateRefreshToken(refreshToken)
            ?? throw AppException.Unauthorized("Refresh token inválido ou expirado.");

        if (await refreshTokenStore.IsFamilyRevokedAsync(claims.FamilyId, cancellationToken))
        {
            throw AppException.Unauthorized("Sessão expirada. Faça login novamente.");
        }

        var storedHash = await refreshTokenStore.GetTokenHashAsync(claims.Jti, cancellationToken);
        if (storedHash is null || !FixedTimeEquals(storedHash, HashToken(refreshToken)))
        {
            if (await refreshTokenStore.IsConsumedAsync(claims.Jti, cancellationToken))
            {
                await refreshTokenStore.RevokeFamilyAsync(claims.FamilyId, RefreshTokenLifetime, cancellationToken);
                logger.LogWarning(
                    "Reutilização de refresh token detectada para o usuário {UserId}. Sessão revogada.",
                    claims.UserId);
            }

            throw AppException.Unauthorized("Refresh token inválido ou expirado.");
        }

        var user = await usuarios.GetByIdAsync(claims.UserId, cancellationToken);

        if (user is null || user.AnonimizadoEm is not null)
        {
            throw AppException.Unauthorized("Refresh token inválido ou expirado.");
        }

        await refreshTokenStore.ConsumeAsync(claims.Jti, RefreshTokenLifetime, cancellationToken);
        var newRefreshToken = await IssueRefreshTokenAsync(user.Id, claims.FamilyId, cancellationToken);

        var (token, _) = tokenService.Generate(user);
        var process = await processos.GetInProgressAsync(user.Id, cancellationToken);

        var response = new LoginResponse(
            "Bearer",
            token,
            options.Value.Jwt.ExpiresInMinutes * 60,
            user.Id,
            user.NomeCompleto,
            user.Email!,
            process?.TipoPerfil,
            process?.Id);

        return new AuthSession(response, newRefreshToken.Token, newRefreshToken.ExpiresAt);
    }

    public async Task<VerifyCodeResponse> VerifyCodeAsync(
        VerifyCodeRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var code = request.Code.Trim().ToUpperInvariant();

        var storedCode = await cache.GetStringAsync(VerificationCodeKeyPrefix + email, cancellationToken);
        if (storedCode is null || !FixedTimeEquals(storedCode, code))
        {
            throw AppException.Validation("Código inválido ou expirado.");
        }

        var user = await usuarios.GetByEmailAsync(email, cancellationToken);

        if (user is null || user.AnonimizadoEm is not null)
        {
            throw AppException.Validation("Código inválido ou expirado.");
        }

        await cache.RemoveAsync(VerificationCodeKeyPrefix + email, cancellationToken);

        var resetToken = GenerateResetToken();
        await cache.SetStringAsync(
            ResetTokenKeyPrefix + HashToken(resetToken),
            user.Id.ToString(CultureInfo.InvariantCulture),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ResetTokenLifetime },
            cancellationToken);

        return new VerifyCodeResponse(resetToken);
    }

    public async Task<MeResponse> MeAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await usuarios.GetByIdAsync(userId, cancellationToken)
            ?? throw AppException.NotFound("Usuário não encontrado.");

        return await BuildMeResponseAsync(user, cancellationToken);
    }

    public async Task<UpdateProfileResult> UpdateProfileAsync(
        long userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var user = await usuarios.GetByIdAsync(userId, cancellationToken);

        if (user is null || user.AnonimizadoEm is not null)
        {
            throw AppException.NotFound("Usuário não encontrado.");
        }

        var fullName = request.FullName.Trim();
        var phone = NormalizePhone(request.Phone);
        var newEmail = request.Email.Trim().ToLowerInvariant();
        var currentEmail = user.Email;

        if (string.Equals(currentEmail, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            ApplyProfileChanges(user, fullName, phone, email: null);
            await usuarios.SaveChangesAsync(cancellationToken);

            return new UpdateProfileResult(await BuildMeResponseAsync(user, cancellationToken), null);
        }

        if (await usuarios.EmailExistsAsync(newEmail, cancellationToken))
        {
            throw AppException.Conflict("Já existe uma conta cadastrada com este e-mail.");
        }

        if (string.IsNullOrWhiteSpace(currentEmail))
        {
            throw AppException.Validation("A conta não possui e-mail cadastrado para confirmar a alteração.");
        }

        var codeKey = ProfileEmailCodeKeyPrefix
            + userId.ToString(CultureInfo.InvariantCulture)
            + ":"
            + HashToken(newEmail);
        var code = request.Code?.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(code))
        {
            return new UpdateProfileResult(null, await RequestEmailChangeCodeAsync(
                user.Id,
                currentEmail,
                newEmail,
                codeKey,
                cancellationToken));
        }

        if (code.Length != VerificationCodeLength)
        {
            throw AppException.Validation("Código inválido ou expirado.");
        }

        var storedCode = await cache.GetStringAsync(codeKey, cancellationToken);
        if (storedCode is null || !FixedTimeEquals(storedCode, code))
        {
            throw AppException.Validation("Código inválido ou expirado.");
        }

        await cache.RemoveAsync(codeKey, cancellationToken);
        ApplyProfileChanges(user, fullName, phone, newEmail);

        try
        {
            await usuarios.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" })
        {
            throw AppException.Conflict("Já existe uma conta cadastrada com este e-mail.");
        }

        return new UpdateProfileResult(await BuildMeResponseAsync(user, cancellationToken), null);
    }

    private async Task<UpdateProfilePendingResponse> RequestEmailChangeCodeAsync(
        long userId,
        string currentEmail,
        string newEmail,
        string codeKey,
        CancellationToken cancellationToken)
    {
        var limitKey = ProfileEmailLimitKeyPrefix + userId.ToString(CultureInfo.InvariantCulture);

        if (await cache.GetStringAsync(limitKey, cancellationToken) is not null)
        {
            throw AppException.TooManyRequests("Aguarde um minuto antes de solicitar um novo código.");
        }

        await cache.SetStringAsync(
            limitKey,
            "1",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = VerificationCodeRequestInterval },
            cancellationToken);

        var code = GenerateVerificationCode();

        await cache.SetStringAsync(
            codeKey,
            code,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = VerificationCodeLifetime },
            cancellationToken);

        await emailSender.SendAsync(
            currentEmail,
            "Isenta+ - código de confirmação de novo e-mail",
            MontarEmailCodigo(
                code,
                $"Recebemos uma solicitação para alterar o e-mail da sua conta para {newEmail}. Use o código abaixo para confirmar essa alteração."),
            cancellationToken);

        logger.LogInformation(
            "Código de alteração de e-mail enviado para o usuário {UserId}.",
            userId);

        return new UpdateProfilePendingResponse(
            "Enviamos um código de confirmação para o seu e-mail atual.",
            true,
            currentEmail);
    }

    private async Task<MeResponse> BuildMeResponseAsync(Usuario user, CancellationToken cancellationToken)
    {
        var process = await processos.GetInProgressAsync(user.Id, cancellationToken);

        return new MeResponse(
            user.Id,
            user.NomeCompleto,
            user.Cpf,
            user.Email,
            user.Telefone,
            process?.TipoPerfil,
            process?.Id);
    }

    private static void ApplyProfileChanges(Usuario user, string fullName, string? phone, string? email)
    {
        user.NomeCompleto = fullName;
        user.Telefone = phone;
        user.AtualizadoEm = DateTime.UtcNow;

        if (email is not null)
        {
            user.Email = email;
        }
    }

    public async Task SendResetCodeAsync(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var limitKey = VerificationCodeLimitKeyPrefix + email;

        if (await cache.GetStringAsync(limitKey, cancellationToken) is not null)
        {
            throw AppException.TooManyRequests("Aguarde um minuto antes de solicitar um novo código.");
        }

        await cache.SetStringAsync(
            limitKey,
            "1",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = VerificationCodeRequestInterval },
            cancellationToken);

        var user = await usuarios.GetByEmailAsync(email, cancellationToken);

        if (user is null || user.AnonimizadoEm is not null || string.IsNullOrEmpty(user.SenhaHash))
        {
            return;
        }

        var code = GenerateVerificationCode();

        await cache.SetStringAsync(
            VerificationCodeKeyPrefix + email,
            code,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = VerificationCodeLifetime },
            cancellationToken);

        await emailSender.SendAsync(
            email,
            "Isenta+ - código de redefinição de senha",
            MontarEmailCodigo(
                code,
                "Recebemos uma solicitação para redefinir a senha da sua conta. Use o código abaixo para continuar."),
            cancellationToken);

        logger.LogInformation("Código de redefinição enviado para o usuário {UserId}.", user.Id);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var tokenKey = ResetTokenKeyPrefix + HashToken(request.Token);
        var rawUserId = await cache.GetStringAsync(tokenKey, cancellationToken);

        if (rawUserId is null
            || !long.TryParse(rawUserId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            throw AppException.Validation("Token de redefinição inválido ou expirado.");
        }

        var user = await usuarios.GetByIdAsync(userId, cancellationToken);

        if (user is null || user.AnonimizadoEm is not null)
        {
            throw AppException.Validation("Token de redefinição inválido ou expirado.");
        }

        await cache.RemoveAsync(tokenKey, cancellationToken);

        user.SenhaHash = passwordHasher.Hash(request.NewPassword);
        user.AtualizadoEm = DateTime.UtcNow;

        await usuarios.SaveChangesAsync(cancellationToken);
    }

    public async Task ChangePasswordAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await usuarios.GetByIdAsync(userId, cancellationToken)
            ?? throw AppException.NotFound("Usuário não encontrado.");

        if (string.IsNullOrEmpty(user.SenhaHash)
            || !passwordHasher.Verify(request.CurrentPassword, user.SenhaHash))
        {
            throw AppException.Validation("Senha atual incorreta.");
        }

        var now = DateTime.UtcNow;
        user.SenhaHash = passwordHasher.Hash(request.NewPassword);
        user.AtualizadoEm = now;

        await usuarios.SaveChangesAsync(cancellationToken);
    }

    public async Task EndSessionAsync(
        string jti,
        DateTime expiresAt,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        await tokensRevogados.RemoveExpiredAsync(DateTime.UtcNow, cancellationToken);

        if (!await tokensRevogados.ExistsAsync(jti, cancellationToken))
        {
            tokensRevogados.Add(new TokenRevogado { Jti = jti, ExpiraEm = expiresAt });
        }

        await tokensRevogados.SaveChangesAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var claims = tokenService.ValidateRefreshToken(refreshToken);
        if (claims is not null)
        {
            await refreshTokenStore.RevokeFamilyAsync(claims.FamilyId, RefreshTokenLifetime, cancellationToken);
        }
    }

    public async Task AnonymizeAccountAsync(long targetUserId, CancellationToken cancellationToken)
    {
        var user = await usuarios.GetByIdAsync(targetUserId, cancellationToken)
            ?? throw AppException.NotFound("Usuário não encontrado.");

        var documents = await documentos.ListByUsuarioAsync(user.Id, cancellationToken);
        var dossiers = await dossies.ListByUsuarioAsync(user.Id, cancellationToken);

        foreach (var document in documents)
        {
            storage.Delete(document.CaminhoArquivo);
        }

        foreach (var dossier in dossiers)
        {
            storage.Delete(dossier.CaminhoArquivo);
        }

        documentos.RemoveRange(documents);
        dossies.RemoveRange(dossiers);
        await condutores.RemoveByUsuarioAsync(user.Id, cancellationToken);
        await tokensRedefinicaoSenha.RemoveAllAsync(user.Id, cancellationToken);

        var now = DateTime.UtcNow;
        user.NomeCompleto = "USUÁRIO ANONIMIZADO";
        user.Cpf = null;
        user.Email = null;
        user.Telefone = null;
        user.SenhaHash = null;
        user.Cep = null;
        user.Logradouro = null;
        user.Numero = null;
        user.Complemento = null;
        user.Bairro = null;
        user.Cidade = null;
        user.Uf = null;
        user.AnonimizadoEm = now;
        user.AtualizadoEm = now;

        await usuarios.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Conta do usuário {UserId} anonimizada.", user.Id);
    }

    private static string NormalizeCpf(string cpf) =>
        CpfAttribute.Value.TryNormalize(cpf, out var normalized)
            ? normalized
            : throw AppException.Validation("CPF inválido.");

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = phone.Where(char.IsAsciiDigit).ToArray();
        return digits.Length == 0 ? null : new string(digits);
    }

    private static string GenerateResetToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))
            .ToLower(CultureInfo.InvariantCulture);

    private async Task<IssuedRefreshToken> IssueRefreshTokenAsync(
        long userId,
        string familyId,
        CancellationToken cancellationToken)
    {
        var refreshToken = tokenService.GenerateRefreshToken(userId, familyId);

        await refreshTokenStore.StoreAsync(
            refreshToken.Jti,
            refreshToken.FamilyId,
            HashToken(refreshToken.Token),
            RefreshTokenLifetime,
            cancellationToken);

        return refreshToken;
    }

    private static string GenerateVerificationCode()
    {
        var code = new char[VerificationCodeLength];
        for (var index = 0; index < code.Length; index++)
        {
            code[index] = VerificationCodeAlphabet[RandomNumberGenerator.GetInt32(VerificationCodeAlphabet.Length)];
        }

        return new string(code);
    }

    private static bool FixedTimeEquals(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(left),
            Encoding.UTF8.GetBytes(right));

    private static DateTime TruncateToSecond(DateTime instant) =>
        new(instant.Ticks - (instant.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);

    private static string FormatarTempoCodigo(TimeSpan duracao)
    {
        if (duracao.TotalMinutes >= 1)
        {
            var minutos = (int)Math.Round(duracao.TotalMinutes);
            if (Math.Abs(duracao.TotalMinutes - minutos) < 0.0001)
            {
                return minutos == 1 ? "1 minuto" : $"{minutos.ToString(CultureInfo.InvariantCulture)} minutos";
            }

            return $"{duracao.TotalMinutes.ToString("0.##", CultureInfo.InvariantCulture)} minutos";
        }

        var segundos = Math.Max(1, (int)Math.Round(duracao.TotalSeconds));
        return segundos == 1 ? "1 segundo" : $"{segundos.ToString(CultureInfo.InvariantCulture)} segundos";
    }

    private static string MontarEmailCodigo(string codigo, string descricao)
    {
        var tempoExpiracao = FormatarTempoCodigo(VerificationCodeLifetime);
        var codigoHtml = WebUtility.HtmlEncode(codigo);
        var descricaoHtml = WebUtility.HtmlEncode(descricao);

        return $"""
            <div style="margin:0;padding:32px 16px;background-color:#eef3f7;font-family:'Outfit','Segoe UI',Arial,Helvetica,sans-serif;">
              <div style="max-width:480px;margin:0 auto;background:#ffffff;border-radius:20px;padding:36px 32px;">
                <div style="text-align:center;color:#16a095;font-size:32px;line-height:1;font-weight:700;letter-spacing:-0.5px;">Isenta+</div>
                <h1 style="margin:28px 0 0;color:#1b365f;font-size:22px;line-height:1.3;font-weight:700;text-align:center;">Seu código de verificação</h1>
                <p style="margin:12px 0 0;color:#35547c;font-size:14px;line-height:1.6;text-align:center;">
                  {descricaoHtml} Ele é válido por <strong style="color:#1b365f;">{tempoExpiracao}</strong>.
                </p>
                <div style="margin:26px auto 0;max-width:280px;background:#f3faf8;border:1px solid #cfe9e5;border-radius:14px;padding:18px 30px;text-align:center;">
                  <span style="display:block;color:#16a095;font-size:36px;line-height:1.1;font-weight:700;letter-spacing:10px;padding-left:10px;">{codigoHtml}</span>
                </div>
                <p style="margin:26px 0 0;color:#7890ad;font-size:12px;line-height:1.6;text-align:center;">
                  Se você não solicitou este código, ignore este e-mail.<br />
                  Por segurança, não compartilhe este código com ninguém.
                </p>
                <div style="margin-top:30px;height:1px;background:#e3ecf1;"></div>
                <p style="margin:18px 0 0;color:#9aabbd;font-size:11px;line-height:1.6;text-align:center;">
                  &copy; Isenta+. Esta é uma mensagem automática, não responda este e-mail.
                </p>
              </div>
            </div>
            """;
    }
}
