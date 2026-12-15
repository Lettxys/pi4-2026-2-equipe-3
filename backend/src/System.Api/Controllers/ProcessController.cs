using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Api.DTO.Common;
using System.Api.DTO.Process;
using System.Api.Interfaces;

namespace System.Api.Controllers;

[ApiController]
[Route("api/processes")]
[Authorize]
[Produces("application/json")]
public sealed class ProcessController(IProcessService processService, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<StartProcessResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StartProcessResponse>> StartProcess(
        [FromBody] StartProcessRequest request,
        CancellationToken cancellationToken)
    {
        var response = await processService.StartProcessAsync(currentUser.Id, request, cancellationToken);
        return Created($"api/processes/{response.ProcessId}", response);
    }

    [HttpGet("{processId:long}")]
    [ProducesResponseType<ProcessProgressResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProcessProgressResponse>> GetProcess(
        long processId,
        CancellationToken cancellationToken)
    {
        var response = await processService.GetProcessProgressAsync(currentUser.Id, processId, cancellationToken);
        return Ok(response);
    }

    [HttpGet("{processId:long}/documents/checklist")]
    [ProducesResponseType<List<DocumentChecklistItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<DocumentChecklistItemResponse>>> GetDocumentChecklist(
        long processId,
        CancellationToken cancellationToken)
    {
        var response = await processService.GetDocumentChecklistAsync(currentUser.Id, processId, cancellationToken);
        return Ok(response);
    }

    [HttpGet("{processId:long}/documents")]
    [ProducesResponseType<List<DocumentItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<DocumentItemResponse>>> ListDocuments(
        long processId,
        CancellationToken cancellationToken)
    {
        var response = await processService.ListDocumentsAsync(currentUser.Id, processId, cancellationToken);
        return Ok(response);
    }

    [HttpGet("{processId:long}/documents/{documentId:long}/download")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadDocument(
        long processId,
        long documentId,
        CancellationToken cancellationToken)
    {
        var file = await processService.DownloadDocumentAsync(currentUser.Id, processId, documentId, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpPost("{processId:long}/documents")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<UploadDocumentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<UploadDocumentResponse>> UploadDocument(
        long processId,
        [FromForm] UploadDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var response = await processService.UploadDocumentAsync(currentUser.Id, processId, request, request.File, cancellationToken);
        return Created($"api/processes/{processId}/documents/{response.DocumentId}", response);
    }

    [HttpGet("{processId:long}/documents/{documentId:long}/validate")]
    [ProducesResponseType<DocumentValidationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DocumentValidationResponse>> ValidateDocument(
        long processId,
        long documentId,
        CancellationToken cancellationToken)
    {
        var response = await processService.ValidateDocumentAsync(currentUser.Id, processId, documentId, cancellationToken);
        return Ok(response);
    }

    [HttpDelete("{processId:long}/documents/{documentId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDocument(
        long processId,
        long documentId,
        CancellationToken cancellationToken)
    {
        await processService.RemoveDocumentAsync(currentUser.Id, processId, documentId, cancellationToken);
        return NoContent();
    }

    [HttpPost("{processId:long}/drivers")]
    [ProducesResponseType<AddDriverResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AddDriverResponse>> AddDriver(
        long processId,
        [FromBody] AddDriverRequest? request,
        CancellationToken cancellationToken)
    {
        var response = await processService.AddDriverAsync(currentUser.Id, processId, request ?? new AddDriverRequest(), cancellationToken);
        return Created($"api/processes/{processId}/drivers/{response.DriverId}", response);
    }

    [HttpGet("{processId:long}/drivers")]
    [ProducesResponseType<ListDriversResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ListDriversResponse>> ListDrivers(
        long processId,
        CancellationToken cancellationToken)
    {
        var response = await processService.ListDriversAsync(currentUser.Id, processId, cancellationToken);
        return Ok(response);
    }

    [HttpDelete("{processId:long}/drivers/{driverId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDriver(
        long processId,
        long driverId,
        CancellationToken cancellationToken)
    {
        await processService.DeleteDriverAsync(currentUser.Id, processId, driverId, cancellationToken);
        return NoContent();
    }

    [HttpGet("{processId:long}/guidance/steps/{stepNumber:int}")]
    [ProducesResponseType<StepGuidanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StepGuidanceResponse>> GetStepGuidance(
        long processId,
        int stepNumber,
        CancellationToken cancellationToken)
    {
        var response = await processService.GetStepGuidanceAsync(currentUser.Id, processId, (short)stepNumber, cancellationToken);
        return Ok(response);
    }

    [HttpGet("{processId:long}/steps/{stepNumber:int}")]
    [ProducesResponseType<StepDataResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StepDataResponse>> GetStepData(
        long processId,
        int stepNumber,
        CancellationToken cancellationToken)
    {
        var response = await processService.GetStepDataAsync(currentUser.Id, processId, (short)stepNumber, cancellationToken);
        return Ok(response);
    }

    [HttpPut("{processId:long}/steps/{stepNumber:int}")]
    [ProducesResponseType<SaveStepDataResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SaveStepDataResponse>> SaveStepData(
        long processId,
        int stepNumber,
        [FromBody] SaveStepDataRequest request,
        CancellationToken cancellationToken)
    {
        var response = await processService.SaveStepDataAsync(currentUser.Id, processId, (short)stepNumber, request, cancellationToken);
        return Ok(response);
    }

    [HttpPost("{processId:long}/steps/{stepNumber:int}/validate")]
    [ProducesResponseType<StepValidationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StepValidationResponse>> ValidateStep(
        long processId,
        int stepNumber,
        CancellationToken cancellationToken,
        [FromQuery] bool financed = false)
    {
        var response = await processService.ValidateStepAsync(currentUser.Id, processId, (short)stepNumber, cancellationToken, financed);
        return Ok(response);
    }

    [HttpGet("{processId:long}/agencies")]
    [ProducesResponseType<List<AgencyStatusResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<AgencyStatusResponse>>> GetAgencies(
        long processId,
        CancellationToken cancellationToken)
    {
        var response = await processService.GetAgenciesAsync(currentUser.Id, processId, cancellationToken);
        return Ok(response);
    }

    [HttpGet("{processId:long}/review")]
    [ProducesResponseType<ProcessReviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProcessReviewResponse>> GetReview(
        long processId,
        CancellationToken cancellationToken)
    {
        var response = await processService.GetReviewAsync(currentUser.Id, processId, cancellationToken);
        return Ok(response);
    }

    [HttpPost("{processId:long}/dossier")]
    [ProducesResponseType<DossierResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DossierResponse>> GenerateDossier(
        long processId,
        CancellationToken cancellationToken)
    {
        var response = await processService.GenerateDossierAsync(currentUser.Id, processId, cancellationToken);
        return Created($"api/processes/{processId}/dossier", response);
    }

    [HttpGet("{processId:long}/dossier/download")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadDossier(
        long processId,
        CancellationToken cancellationToken)
    {
        var file = await processService.DownloadDossierAsync(currentUser.Id, processId, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
