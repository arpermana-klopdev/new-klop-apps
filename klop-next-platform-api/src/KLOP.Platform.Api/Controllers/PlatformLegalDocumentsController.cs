using KLOP.Platform.Api.Endpoints.Legal;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/platform/legal-documents")]
[Authorize]
[Tags("Platform Legal Documents")]
public sealed class PlatformLegalDocumentsController(LegalDocumentsService service) : ControllerBase
{
    private const long MaximumMultipartRequestBytes = 52_690_432;

    [HttpGet("permissions")]
    [EndpointSummary("Get the authenticated user's effective legal document permissions")]
    [ProducesResponseType(typeof(ApiEnvelope<PlatformLegalDocumentPermissionsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Permissions(CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.Permissions(HttpContext, service, cancellationToken);

    [HttpGet("/api/v1/platform/legal-documents/")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [EndpointSummary("List legal documents and versions")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<LegalDocumentResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> List(CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.List(HttpContext, service, cancellationToken);

    [HttpGet("{legalDocumentId:guid}")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [EndpointSummary("Get legal document details and version history")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalDocumentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<IResult> Get(
        [FromRoute] Guid legalDocumentId,
        CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.Get(legalDocumentId, HttpContext, service, cancellationToken);

    [HttpPost("/api/v1/platform/legal-documents/")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [PlatformPermission(PlatformLegalDocumentPermissions.DraftCreate)]
    [RequestSizeLimit(MaximumMultipartRequestBytes)]
    [Consumes("multipart/form-data")]
    [EndpointSummary("Upload a PDF as a new legal document draft version")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalDocumentResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> CreateDraft(CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.CreateDraft(HttpContext, service, cancellationToken);

    [HttpPut("versions/{documentVersionId:guid}")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [PlatformPermission(PlatformLegalDocumentPermissions.DraftEdit)]
    [EndpointSummary("Update draft metadata and registration scopes")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalDocumentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> UpdateDraft(
        [FromRoute] Guid documentVersionId,
        [FromBody] LegalDocumentDraftUpdateRequest request,
        CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.UpdateDraft(documentVersionId, request, HttpContext, service,
            cancellationToken);

    [HttpGet("versions/{documentVersionId:guid}/preview")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [PlatformPermission(PlatformLegalDocumentPermissions.DraftPreview)]
    [Produces("application/pdf")]
    [EndpointSummary("Preview a private legal document draft PDF")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Preview(
        [FromRoute] Guid documentVersionId,
        CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.Preview(documentVersionId, HttpContext, service, cancellationToken);

    [HttpPost("versions/{documentVersionId:guid}/submit-for-approval")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [PlatformPermission(PlatformLegalDocumentPermissions.Submit)]
    [EndpointSummary("Submit a validated draft for approval")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalDocumentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Submit(
        [FromRoute] Guid documentVersionId,
        CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.Submit(documentVersionId, HttpContext, service, cancellationToken);

    [HttpPost("versions/{documentVersionId:guid}/approve")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [PlatformPermission(PlatformLegalDocumentPermissions.Approve)]
    [EndpointSummary("Approve or reject a submitted legal document")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalDocumentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Decide(
        [FromRoute] Guid documentVersionId,
        [FromBody] LegalDocumentApprovalRequest request,
        CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.Decide(documentVersionId, request, HttpContext, service, cancellationToken);

    [HttpPost("versions/{documentVersionId:guid}/publish")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [PlatformPermission(PlatformLegalDocumentPermissions.Publish)]
    [EndpointSummary("Publish an approved legal document version")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalDocumentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Publish(
        [FromRoute] Guid documentVersionId,
        CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.Publish(documentVersionId, HttpContext, service, cancellationToken);

    [HttpPost("versions/{documentVersionId:guid}/archive")]
    [PlatformPermission(PlatformLegalDocumentPermissions.Read)]
    [PlatformPermission(PlatformLegalDocumentPermissions.Archive)]
    [EndpointSummary("Archive a superseded published legal document version")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalDocumentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Archive(
        [FromRoute] Guid documentVersionId,
        CancellationToken cancellationToken) =>
        PlatformLegalDocumentHandlers.Archive(documentVersionId, HttpContext, service, cancellationToken);
}
