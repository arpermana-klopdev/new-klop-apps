using KLOP.Platform.Api.Endpoints.System;
using KLOP.Platform.Api.Logging;
using KLOP.Platform.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
public sealed class SystemController(HealthCheckService healthChecks, KeyMaterial keyMaterial) : ControllerBase
{
    [HttpGet("/health/live")]
    [AllowAnonymous]
    [RoutineHealthCheckLoggingMetadata]
    [Tags("Health")]
    [EndpointSummary("Check process liveness")]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    public IResult Live() => SystemHandlers.Live();

    [Route("/health/ready")]
    [AllowAnonymous]
    [RoutineHealthCheckLoggingMetadata]
    [Tags("Health")]
    [EndpointSummary("Check SQL readiness")]
    [EndpointDescription("Reports healthy, degraded or unhealthy without exposing dependency details.")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Ready(CancellationToken cancellationToken)
    {
        var report = await healthChecks.CheckHealthAsync(
            check => check.Tags.Contains("ready"), cancellationToken);
        Response.StatusCode = report.Status == HealthStatus.Healthy
            ? StatusCodes.Status200OK
            : StatusCodes.Status503ServiceUnavailable;
        await SystemHandlers.WriteReadinessResponse(HttpContext, report);
        return new EmptyResult();
    }

    [HttpGet("/.well-known/jwks.json")]
    [AllowAnonymous]
    [Tags("Authentication")]
    [EndpointSummary("Get public signing keys")]
    [ProducesResponseType(typeof(JwksResponse), StatusCodes.Status200OK)]
    public IResult PublicJwks() => SystemHandlers.PublicJwks(keyMaterial);
}
