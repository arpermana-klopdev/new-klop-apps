using System.Reflection;
using KLOP.Core.Api.Authorization;
using KLOP.Core.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.Api.Controllers;

[ApiController]
[Route("api/v1/system")]
[Authorize]
public sealed class SystemController(
    IReadinessCheck readinessCheck,
    IHostEnvironment environment) : ControllerBase
{
    [HttpGet("health")]
    [Authorize(Policy = CorePermissions.SystemInfoRead)]
    public IActionResult Health() => Ok(new { status = "Healthy" });

    [HttpGet("readiness")]
    [Authorize(Policy = CorePermissions.SystemInfoRead)]
    public async Task<IActionResult> Readiness(CancellationToken cancellationToken)
    {
        var ready = await readinessCheck.IsReadyAsync(cancellationToken);
        return ready
            ? Ok(new { status = "Ready" })
            : StatusCode(StatusCodes.Status503ServiceUnavailable, new { status = "NotReady" });
    }

    [HttpGet("version")]
    [Authorize(Policy = CorePermissions.SystemInfoRead)]
    public IActionResult Version()
    {
        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "0.1.0";
        return Ok(new { version, environment = environment.EnvironmentName });
    }
}
