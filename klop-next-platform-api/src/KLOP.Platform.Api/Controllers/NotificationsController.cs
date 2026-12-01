using KLOP.Platform.Api.Endpoints.Notifications;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/platform/notifications")]
[Authorize]
[Tags("Platform Notifications")]
public sealed class NotificationsController(NotificationManagementService service) : ControllerBase
{
    [HttpGet("permissions")]
    [EndpointSummary("Get the caller's effective notification permissions")]
    [ProducesResponseType(typeof(ApiEnvelope<NotificationPermissionsResponse>), StatusCodes.Status200OK)]
    public Task<IResult> Permissions(CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Permissions(HttpContext, service, cancellationToken);

    [HttpGet("templates")]
    [PlatformPermission(NotificationPermissions.Read)]
    [EndpointSummary("List notification templates and active versions")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<NotificationTemplateSummary>>), StatusCodes.Status200OK)]
    public Task<IResult> Templates(CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Templates(HttpContext, service, cancellationToken);

    [HttpGet("templates/{templateId:guid}")]
    [PlatformPermission(NotificationPermissions.Read)]
    [EndpointSummary("Get notification template details and version history")]
    [ProducesResponseType(typeof(ApiEnvelope<NotificationTemplateDetail>), StatusCodes.Status200OK)]
    public Task<IResult> Template(
        [FromRoute] Guid templateId,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Template(templateId, HttpContext, service, cancellationToken);

    [HttpPost("templates")]
    [PlatformPermission(NotificationPermissions.DraftCreate)]
    [EndpointSummary("Create a notification template draft")]
    [ProducesResponseType(typeof(ApiEnvelope<NotificationTemplateDraftResult>), StatusCodes.Status201Created)]
    public Task<IResult> CreateDraft(
        [FromBody] CreateNotificationTemplateRequest request,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.CreateDraft(request, HttpContext, service, cancellationToken);

    [HttpPut("versions/{versionId:guid}")]
    [PlatformPermission(NotificationPermissions.DraftEdit)]
    [EndpointSummary("Edit a notification template draft using optimistic concurrency")]
    [ProducesResponseType(typeof(ApiEnvelope<NotificationTemplateDraftResult>), StatusCodes.Status200OK)]
    public Task<IResult> UpdateDraft(
        [FromRoute] Guid versionId,
        [FromBody] NotificationTemplateDraftRequest request,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.UpdateDraft(versionId, request, HttpContext, service, cancellationToken);

    [HttpPost("versions/{versionId:guid}/preview")]
    [PlatformPermission(NotificationPermissions.Preview)]
    [EndpointSummary("Render a notification draft with synthetic preview values only")]
    [ProducesResponseType(typeof(ApiEnvelope<NotificationTemplatePreviewResponse>), StatusCodes.Status200OK)]
    public Task<IResult> Preview(
        [FromRoute] Guid versionId,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Preview(versionId, HttpContext, service, cancellationToken);

    [HttpPost("versions/{versionId:guid}/submit")]
    [PlatformPermission(NotificationPermissions.Submit)]
    [EndpointSummary("Submit a notification template version for approval")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<NotificationTemplateVersion>>), StatusCodes.Status200OK)]
    public Task<IResult> Submit(
        [FromRoute] Guid versionId,
        [FromBody] NotificationDecisionRequest request,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Submit(versionId, request, HttpContext, service, cancellationToken);

    [HttpPost("versions/{versionId:guid}/approval")]
    [PlatformPermission(NotificationPermissions.Approve)]
    [EndpointSummary("Approve or reject a submitted notification template version")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<NotificationTemplateVersion>>), StatusCodes.Status200OK)]
    public Task<IResult> Decide(
        [FromRoute] Guid versionId,
        [FromBody] NotificationDecisionRequest request,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Decide(versionId, request, HttpContext, service, cancellationToken);

    [HttpPost("versions/{versionId:guid}/activate")]
    [PlatformPermission(NotificationPermissions.Activate)]
    [EndpointSummary("Activate an approved notification template version")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<NotificationTemplateVersion>>), StatusCodes.Status200OK)]
    public Task<IResult> Activate(
        [FromRoute] Guid versionId,
        [FromBody] NotificationDecisionRequest request,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Activate(versionId, request, HttpContext, service, cancellationToken);

    [HttpPost("versions/{versionId:guid}/archive")]
    [PlatformPermission(NotificationPermissions.Archive)]
    [EndpointSummary("Archive a superseded notification template version")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<NotificationTemplateVersion>>), StatusCodes.Status200OK)]
    public Task<IResult> Archive(
        [FromRoute] Guid versionId,
        [FromBody] NotificationDecisionRequest request,
        CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Archive(versionId, request, HttpContext, service, cancellationToken);

    [HttpGet("channels")]
    [PlatformPermission(NotificationPermissions.Read)]
    [EndpointSummary("List database-backed notification channels and readiness")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<NotificationChannelStatus>>), StatusCodes.Status200OK)]
    public Task<IResult> Channels(CancellationToken cancellationToken) =>
        NotificationManagementHandlers.Channels(HttpContext, service, cancellationToken);

    [HttpGet("history")]
    [PlatformPermission(NotificationPermissions.History)]
    [EndpointSummary("List paginated notification delivery history")]
    [ProducesResponseType(typeof(ApiEnvelope<NotificationDeliveryHistoryPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<IResult> History(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        NotificationManagementHandlers.History(HttpContext, service, cancellationToken, pageNumber, pageSize);

    [HttpGet("settings/readiness")]
    [PlatformPermission(NotificationPermissions.SettingsRead)]
    [EndpointSummary("Get safe SMTP and template rollout readiness metadata")]
    [ProducesResponseType(typeof(ApiEnvelope<NotificationSettingsReadiness>), StatusCodes.Status200OK)]
    public Task<IResult> SettingsReadiness(CancellationToken cancellationToken) =>
        NotificationManagementHandlers.SettingsReadiness(HttpContext, service, cancellationToken);
}
