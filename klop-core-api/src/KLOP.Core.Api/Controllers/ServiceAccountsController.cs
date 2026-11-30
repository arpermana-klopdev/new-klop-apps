using KLOP.Core.Api.Authorization;
using KLOP.Core.Contracts.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.Api.Controllers;

[ApiController]
[Route("api/v1/service-accounts")]
[Authorize]
public sealed class ServiceAccountsController : ControllerBase
{
    [HttpGet("me")]
    public IActionResult Me()
    {
        if (!Guid.TryParse(User.FindFirst("service_account_id")?.Value, out var serviceAccountId)
            || User.FindFirst("service_account_code")?.Value is not { } accountCode
            || User.FindFirst("service_account_display_name")?.Value is not { } displayName
            || User.FindFirst("service_account_type")?.Value is not { } accountType)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Authenticated service account metadata is unavailable.");
        }

        return Ok(new ServiceAccountResponse(serviceAccountId, accountCode, displayName, accountType));
    }
}
