using KLOP.Core.Api.Authorization;
using KLOP.Core.Application.Abstractions.Configuration;
using KLOP.Core.Contracts.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.Api.Controllers;

[ApiController]
[Route("api/v1/configurations")]
[Authorize(Policy = CorePermissions.ConfigurationRead)]
public sealed class ConfigurationsController(IConfigurationCatalog configurationCatalog) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<ConfigurationMetadataResponse>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["pagination"] = ["Page must be positive and pageSize must be between 1 and 100."]
            }));
        }

        var metadata = await configurationCatalog.GetMetadataAsync(cancellationToken);
        var offset = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = metadata
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .Skip(offset)
            .Take(pageSize)
            .Select(item => new ConfigurationMetadataResponse(
                item.Key,
                item.Category,
                item.ValueType,
                item.Sensitive,
                item.Editable,
                item.RequiresRestart,
                item.Version))
            .ToArray();

        return Ok(new PagedResponse<ConfigurationMetadataResponse>(
            items,
            page,
            pageSize,
            metadata.Count));
    }
}
