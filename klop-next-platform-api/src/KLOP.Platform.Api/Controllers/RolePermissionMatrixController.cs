using KLOP.Platform.Api.Endpoints.RolePermissionMatrix;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/platform/role-permissions")]
[Authorize]
[Tags("Platform Role & Permission Matrix")]
public sealed class RolePermissionMatrixController(RolePermissionMatrixService service) : ControllerBase
{
    [HttpGet("access")]
    [EndpointSummary("Get the caller's effective matrix access capabilities")]
    [ProducesResponseType(typeof(ApiEnvelope<RolePermissionMatrixAccessResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Access(CancellationToken cancellationToken) =>
        RolePermissionMatrixHandlers.Access(HttpContext, service, cancellationToken);

    [HttpGet("matrix")]
    [PlatformPermission(RolePermissionMatrixPermissions.Read)]
    [EndpointSummary("Load the database-backed unified role and permission matrix")]
    [ProducesResponseType(typeof(ApiEnvelope<RolePermissionMatrixResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Get(CancellationToken cancellationToken) =>
        RolePermissionMatrixHandlers.Get(HttpContext, service, cancellationToken);

    [HttpGet("history")]
    [PlatformPermission(RolePermissionMatrixPermissions.Read)]
    [EndpointSummary("View permission grant change history")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<RolePermissionMatrixHistoryEntry>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> History(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        RolePermissionMatrixHandlers.History(HttpContext, service, cancellationToken, pageNumber, pageSize);

    [HttpPost("changes/validate")]
    [PlatformPermission(RolePermissionMatrixPermissions.Update)]
    [EndpointSummary("Validate a proposed role permission batch without applying it")]
    [ProducesResponseType(typeof(ApiEnvelope<RolePermissionMatrixValidationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Validate(
        [FromBody] RolePermissionMatrixBatchRequest request,
        CancellationToken cancellationToken) =>
        RolePermissionMatrixHandlers.Validate(request, HttpContext, service, cancellationToken);

    [HttpPost("changes")]
    [PlatformPermission(RolePermissionMatrixPermissions.Update)]
    [EndpointSummary("Atomically save a validated role permission batch")]
    [ProducesResponseType(typeof(ApiEnvelope<RolePermissionMatrixSaveResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Save(
        [FromBody] RolePermissionMatrixBatchRequest request,
        CancellationToken cancellationToken) =>
        RolePermissionMatrixHandlers.Save(request, HttpContext, service, cancellationToken);
}
