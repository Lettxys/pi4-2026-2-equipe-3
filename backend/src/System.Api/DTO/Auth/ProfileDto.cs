using System.ComponentModel.DataAnnotations;

namespace System.Api.DTO.Auth;

public sealed class UpdateProfileRequest
{
    [Required(ErrorMessage = "O nome completo é obrigatório.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "O nome completo precisa ter entre 3 e 150 caracteres.")]
    public string FullName { get; init; } = string.Empty;

    [StringLength(20, ErrorMessage = "O telefone precisa ter no máximo 20 caracteres.")]
    public string? Phone { get; init; }

    [Required(ErrorMessage = "O e-mail é obrigatório.")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    [StringLength(150, ErrorMessage = "O e-mail precisa ter no máximo 150 caracteres.")]
    public string Email { get; init; } = string.Empty;

    public string? Code { get; init; }
}

public sealed record UpdateProfilePendingResponse(
    string Message,
    bool EmailConfirmationRequired,
    string Email);

public sealed record UpdateProfileResult(
    MeResponse? Profile,
    UpdateProfilePendingResponse? Pending);
