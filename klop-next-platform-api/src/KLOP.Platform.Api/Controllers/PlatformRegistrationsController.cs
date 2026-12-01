using KLOP.Platform.Api.Endpoints.Registrations;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/platform/registrations")]
[Authorize]
[Tags("Platform Registrations")]
public sealed class PlatformRegistrationsController(
    PlatformRegistrationPermissionService permissionService,
    PlatformRegistrationService service) : ControllerBase
{
    [HttpGet("permissions")]
    [EndpointSummary("Get the authenticated user's effective registration permissions")]
    [ProducesResponseType(typeof(ApiEnvelope<PlatformRegistrationPermissionsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Permissions(CancellationToken cancellationToken) =>
        PlatformRegistrationHandlers.Permissions(HttpContext, permissionService, cancellationToken);

    [HttpGet("summary")]
    [PlatformPermission(PlatformRegistrationPermissions.Read)]
    [EndpointSummary("Get registration summary counts by registration type")]
    [ProducesResponseType(typeof(ApiEnvelope<PlatformRegistrationSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Summary(
        [FromQuery] string? registrationType,
        CancellationToken cancellationToken) =>
        PlatformRegistrationHandlers.Summary(registrationType, HttpContext, service, cancellationToken);

    [HttpGet("/api/v1/platform/registrations/")]
    [PlatformPermission(PlatformRegistrationPermissions.Read)]
    [EndpointSummary("Search and page registration applications")]
    [ProducesResponseType(typeof(ApiEnvelope<PlatformRegistrationPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> List(
        [FromQuery] string? registrationType,
        [FromQuery] string? search,
        [FromQuery] string? emailVerificationStatus,
        [FromQuery] string? applicationStatus,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var parameters = new PlatformRegistrationListParameters(registrationType, search,
            emailVerificationStatus, applicationStatus, pageNumber, pageSize);
        return PlatformRegistrationHandlers.List(parameters, HttpContext, service, cancellationToken);
    }

    [HttpGet("{registrationApplicationId:long}")]
    [PlatformPermission(PlatformRegistrationPermissions.Read)]
    [EndpointSummary("Get registration application details")]
    [ProducesResponseType(typeof(ApiEnvelope<PlatformRegistrationDetail>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Get(
        [FromRoute] long registrationApplicationId,
        CancellationToken cancellationToken) =>
        PlatformRegistrationHandlers.Get(registrationApplicationId, HttpContext, service, cancellationToken);

    [HttpGet("{registrationApplicationId:long}/timeline")]
    [PlatformPermission(PlatformRegistrationPermissions.Read)]
    [EndpointSummary("Get persisted registration and verification timeline events")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<PlatformRegistrationTimelineEvent>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Timeline(
        [FromRoute] long registrationApplicationId,
        CancellationToken cancellationToken) =>
        PlatformRegistrationHandlers.Timeline(registrationApplicationId, HttpContext, service, cancellationToken);
}
