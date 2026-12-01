using KLOP.Platform.Api.Endpoints.Master;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/master")]
[Tags("Master Data")]
public sealed class MasterDataController(IPlatformRepository repository) : ControllerBase
{
    [HttpGet("organization-types")]
    [AllowAnonymous]
    [EndpointSummary("List organization types")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<OrganizationType>>), StatusCodes.Status200OK)]
    public Task<IResult> ListOrganizationTypes(CancellationToken cancellationToken) =>
        MasterHandlers.ListOrganizationTypes(HttpContext, repository, cancellationToken);

    [HttpGet("tenant-types")]
    [AllowAnonymous]
    [EndpointSummary("List active tenant types")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<TenantTypeReference>>), StatusCodes.Status200OK)]
    public Task<IResult> ListTenantTypes(CancellationToken cancellationToken) =>
        MasterHandlers.ListTenantTypes(HttpContext, repository, cancellationToken);
}
