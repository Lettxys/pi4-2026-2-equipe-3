using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Api.DTO.Common;
using System.Api.Models.Enums;

namespace System.Api.DTO.Process;

public sealed class StartProcessRequest
{
    [Required(ErrorMessage = "O perfil é obrigatório.")]
    [EnumDataType(typeof(TipoPerfil), ErrorMessage = "Perfil inválido.")]
    public TipoPerfil ProfileType { get; init; }

    [Required(ErrorMessage = "O tipo de deficiência é obrigatório.")]
    [EnumDataType(typeof(TipoDeficiencia), ErrorMessage = "Tipo de deficiência inválido.")]
    public TipoDeficiencia DisabilityType { get; init; }

    [Required(ErrorMessage = "É necessário confirmar que deseja apenas veículo zero quilômetro.")]
    [Range(typeof(bool), "true", "true", ErrorMessage = "É necessário confirmar que deseja apenas veículo zero quilômetro.")]
    public bool ConfirmsNewVehicleOnly { get; init; }
}

public sealed record StartProcessResponse(
    long ProcessId,
    TipoPerfil ProfileType,
    TipoDeficiencia DisabilityType,
    short CurrentStep,
    StatusProcesso Status,
    DateTime CreatedAt);

public sealed class AddDriverRequest
{
    [Range(1, 3, ErrorMessage = "A posição do condutor deve ser entre 1 e 3.")]
    public short? Position { get; init; }

    [StringLength(150, MinimumLength = 3, ErrorMessage = "O nome completo precisa ter entre 3 e 150 caracteres.")]
    public string? FullName { get; init; }

    [Cpf]
    public string? Cpf { get; init; }

    [Cnh]
    public string? Cnh { get; init; }

    public DateOnly? CnhExpiresAt { get; init; }

    [EnumDataType(typeof(Parentesco), ErrorMessage = "Parentesco inválido.")]
    public Parentesco? Relationship { get; init; }
}

public sealed record AddDriverResponse(
    long DriverId,
    string FullName,
    int RegisteredDriversCount,
    int MaxAllowedDrivers,
    string Status);

public sealed record DriverResponse(
    long DriverId,
    string? FullName,
    string? CpfMasked,
    string? CnhMasked,
    DateOnly? CnhExpiresAt,
    Parentesco? Relationship,
    DateTime CreatedAt,
    short Position = 1);

public sealed record ListDriversResponse(
    int RegisteredDriversCount,
    int MaxAllowedDrivers,
    IReadOnlyList<DriverResponse> Drivers);

public sealed record DocumentItemResponse(
    long DocumentId,
    string DocumentType,
    long? AuthorizedDriverId,
    short? DriverPosition,
    string FileName,
    string ContentType,
    int SizeBytes,
    StatusDocumento Status,
    DateOnly? IssuedAt,
    DateOnly? ExpirationDate,
    DateTime UploadedAt);

public sealed record DownloadedFileResult(
    byte[] Content,
    string ContentType,
    string FileName);

public sealed record StepGuidanceResponse(
    short StepNumber,
    string Title,
    Orgao? Agency,
    string SimplifiedExplanation,
    IReadOnlyList<string> ActionSteps,
    string? Notice);

public sealed record StepValidationError(
    string Code,
    string? Field,
    long? DocumentId,
    string Message);

public sealed record StepValidationResponse(
    short Step,
    bool IsValidated,
    short? NextStep,
    StatusProcesso ProcessStatus,
    IReadOnlyList<StepValidationError> ValidationErrors);

public sealed record StepFieldResponse(
    string Name,
    string Label,
    string Type,
    bool Required,
    object? Value);

public sealed record StepDataResponse(
    short StepNumber,
    IReadOnlyList<StepFieldResponse> Fields);

public sealed class SaveStepDataRequest
{
    public Dictionary<string, JsonElement> Values { get; init; } = new();
}

public sealed record SaveStepDataResponse(
    long ProcessId,
    short StepNumber,
    DateTime SavedAt);

public sealed record AgencyStatusResponse(
    Orgao Agency,
    string Status,
    string Description);

public sealed record ProcessReviewResponse(
    long ProcessId,
    bool IsDataComplete,
    bool AreDocumentsValid,
    bool CanConclude,
    IReadOnlyList<string> PendingItems);

public sealed record DossierResponse(
    long DossierId,
    long ProcessId,
    string DossierUrl,
    StatusDossie Status,
    DateTime GeneratedAt,
    int TotalDocumentsIncluded);
