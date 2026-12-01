using KLOP.Platform.Api.Endpoints.SystemConfiguration;
using KLOP.Platform.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/platform/configurations")]
[Authorize]
[Tags("Platform System Configuration")]
public sealed class SystemConfigurationController(
    SystemConfigurationService service,
    IPlatformPermissionRepository permissionRepository) : ControllerBase
{
    [HttpGet("permissions")]
    [EndpointSummary("Discover effective configuration-management capabilities")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationAccessResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public Task<IResult> Permissions(CancellationToken cancellationToken) =>
        SystemConfigurationHandlers.Permissions(HttpContext, permissionRepository, cancellationToken);

    [HttpGet("catalog")]
    [PlatformPermission(SystemConfigurationPermissions.Read)]
    [EndpointSummary("Read the explicitly classified safe configuration catalog")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationCatalogPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> Catalog(
        [FromQuery] string? category = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default) =>
        SystemConfigurationHandlers.Catalog(HttpContext, service, cancellationToken, category, pageNumber,
            pageSize);

    [HttpGet("requests")]
    [PlatformPermission(SystemConfigurationPermissions.Read)]
    [EndpointSummary("List configuration change requests without exposing configuration values")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationRequestPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> Requests(
        [FromQuery] string status = "ALL",
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default) =>
        SystemConfigurationHandlers.Requests(HttpContext, service, cancellationToken, status, pageNumber,
            pageSize);

    [HttpGet("approvals")]
    [PlatformPermission(SystemConfigurationPermissions.Approve)]
    [EndpointSummary("List submitted configuration requests awaiting an independent decision")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationRequestPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> Approvals(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default) =>
        SystemConfigurationHandlers.Approvals(HttpContext, service, cancellationToken, pageNumber, pageSize);

    [HttpGet("history")]
    [PlatformPermission(SystemConfigurationPermissions.History)]
    [EndpointSummary("Read deterministic applied configuration history")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationHistoryPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> History(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default) =>
        SystemConfigurationHandlers.History(HttpContext, service, cancellationToken, pageNumber, pageSize);

    [HttpPost("requests")]
    [PlatformPermission(SystemConfigurationPermissions.RequestCreate)]
    [EndpointSummary("Create a draft for the explicitly supported bounded integer candidate")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationDraftResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> CreateDraft(
        [FromBody] SystemConfigurationDraftRequest request,
        CancellationToken cancellationToken) =>
        SystemConfigurationHandlers.CreateDraft(request, HttpContext, service, cancellationToken);

    [HttpPut("requests/{requestId:guid}")]
    [PlatformPermission(SystemConfigurationPermissions.RequestEdit)]
    [EndpointSummary("Update an unsubmitted configuration request")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationDraftResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> UpdateDraft(
        [FromRoute] Guid requestId,
        [FromBody] SystemConfigurationDraftUpdate request,
        CancellationToken cancellationToken) =>
        SystemConfigurationHandlers.UpdateDraft(requestId, request, HttpContext, service, cancellationToken);

    [HttpPost("requests/{requestId:guid}/submit")]
    [PlatformPermission(SystemConfigurationPermissions.Submit)]
    [EndpointSummary("Submit a configuration request for independent approval")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationDraftResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Submit(
        [FromRoute] Guid requestId,
        [FromBody] SystemConfigurationTransitionRequest request,
        CancellationToken cancellationToken) =>
        SystemConfigurationHandlers.Submit(requestId, request, HttpContext, service, cancellationToken);

    [HttpPost("requests/{requestId:guid}/approval")]
    [PlatformPermission(SystemConfigurationPermissions.Approve)]
    [EndpointSummary("Approve or reject a submitted configuration request")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationDraftResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Decide(
        [FromRoute] Guid requestId,
        [FromBody] SystemConfigurationDecisionRequest request,
        CancellationToken cancellationToken) =>
        SystemConfigurationHandlers.Decide(requestId, request, HttpContext, service, cancellationToken);

    [HttpPost("requests/{requestId:guid}/cancel")]
    [PlatformPermission(SystemConfigurationPermissions.Cancel)]
    [EndpointSummary("Cancel an owned draft or submitted configuration request")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationDraftResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Cancel(
        [FromRoute] Guid requestId,
        [FromBody] SystemConfigurationTransitionRequest request,
        CancellationToken cancellationToken) =>
        SystemConfigurationHandlers.Cancel(requestId, request, HttpContext, service, cancellationToken);

    [HttpPost("requests/{requestId:guid}/apply")]
    [PlatformPermission(SystemConfigurationPermissions.Apply)]
    [EndpointSummary("Apply an approved configuration request exactly once")]
    [ProducesResponseType(typeof(ApiEnvelope<SystemConfigurationDraftResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<IResult> Apply(
        [FromRoute] Guid requestId,
        [FromBody] SystemConfigurationTransitionRequest request,
        CancellationToken cancellationToken) =>
        SystemConfigurationHandlers.Apply(requestId, request, HttpContext, service, cancellationToken);
}
