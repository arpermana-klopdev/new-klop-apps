using KLOP.Platform.Api.Endpoints.Tenants;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/tenants")]
[Authorize]
[Tags("Tenants")]
public sealed class TenantsController(
    TenantManagementService service,
    TenantPermissionDiscoveryService permissionDiscovery,
    IAuthorizationService authorization) : ControllerBase
{
    [HttpGet("{tenantId:long}/permissions")]
    [EndpointSummary("Get the authenticated user's effective permissions for a tenant")]
    [ProducesResponseType(typeof(ApiEnvelope<TenantPermissionsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Permissions(
        [FromRoute] long tenantId,
        CancellationToken cancellationToken) =>
        TenantHandlers.Permissions(tenantId, HttpContext, permissionDiscovery, cancellationToken);

    [HttpGet("mine")]
    [EndpointSummary("List the current user's tenants")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<TenantSummary>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public Task<IResult> ListMine(CancellationToken cancellationToken) =>
        TenantHandlers.ListMine(HttpContext, service, cancellationToken);

    [HttpPost("/api/v1/tenants/")]
    [EndpointSummary("Create a tenant")]
    [EndpointDescription("Creates a tenant with the authenticated user as owner; registration settings are enforced.")]
    [ProducesResponseType(typeof(ApiEnvelope<TenantCreateResult>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> Create(
        [FromBody] TenantCreateRequest request,
        CancellationToken cancellationToken) =>
        TenantHandlers.Create(request, HttpContext, service, cancellationToken);

    [HttpPost("{tenantId:long}/invitations")]
    [EndpointSummary("Invite an existing user")]
    [EndpointDescription("Requires the tenant.members.invite permission for the tenant.")]
    [ProducesResponseType(typeof(ApiEnvelope<MembershipIdResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> Invite(
        [FromRoute] long tenantId,
        [FromBody] InviteRequest request,
        CancellationToken cancellationToken) =>
        TenantHandlers.Invite(tenantId, request, HttpContext, service, authorization, cancellationToken);

    [HttpPost("memberships/{membershipId:long}/accept")]
    [EndpointSummary("Accept a tenant invitation")]
    [ProducesResponseType(typeof(ApiEnvelope<AcceptedResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public Task<IResult> AcceptInvitation(
        [FromRoute] long membershipId,
        CancellationToken cancellationToken) =>
        TenantHandlers.AcceptInvitation(membershipId, HttpContext, service, cancellationToken);

    [HttpDelete("{tenantId:long}/memberships/{membershipId:long}")]
    [EndpointSummary("Remove a tenant member")]
    [EndpointDescription("Requires the tenant.members.remove permission for the tenant.")]
    [ProducesResponseType(typeof(ApiEnvelope<RemovedResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> RemoveMember(
        [FromRoute] long tenantId,
        [FromRoute] long membershipId,
        CancellationToken cancellationToken) =>
        TenantHandlers.RemoveMember(tenantId, membershipId, HttpContext, service, authorization, cancellationToken);

    [HttpPost("{tenantId:long}/memberships/{membershipId:long}/roles")]
    [EndpointSummary("Assign a tenant role")]
    [EndpointDescription("Requires the tenant.roles.assign permission for the tenant.")]
    [ProducesResponseType(typeof(ApiEnvelope<AssignedResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> AssignRole(
        [FromRoute] long tenantId,
        [FromRoute] long membershipId,
        [FromBody] RoleRequest request,
        CancellationToken cancellationToken) =>
        TenantHandlers.AssignRole(tenantId, membershipId, request, HttpContext, service, authorization,
            cancellationToken);

    [HttpDelete("{tenantId:long}/memberships/{membershipId:long}/roles/{roleCode}")]
    [EndpointSummary("Revoke a tenant role")]
    [EndpointDescription("Requires the tenant.roles.assign permission for the tenant.")]
    [ProducesResponseType(typeof(ApiEnvelope<RevokedResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public Task<IResult> RevokeRole(
        [FromRoute] long tenantId,
        [FromRoute] long membershipId,
        [FromRoute] string roleCode,
        CancellationToken cancellationToken) =>
        TenantHandlers.RevokeRole(tenantId, membershipId, roleCode, HttpContext, service, authorization,
            cancellationToken);
}
