using System.Security.Claims;

namespace KLOP.Core.Api.Authentication;

public sealed record VerifiedPlatformIdentity(
    string ActorReference,
    string? TenantReference,
    string ScopeCode);

public interface IPlatformIdentityAssertionVerifier
{
    VerifiedPlatformIdentity? Verify(string? assertion, ClaimsPrincipal servicePrincipal);
}

public static class VerifiedPlatformIdentityClaims
{
    public const string ActorReference = "klop_verified_actor_reference";
    public const string TenantReference = "klop_verified_tenant_reference";
    public const string ScopeCode = "klop_verified_scope";

    public static VerifiedPlatformIdentity? FromPrincipal(ClaimsPrincipal principal)
    {
        var actor = principal.FindFirstValue(ActorReference);
        var scope = principal.FindFirstValue(ScopeCode);
        var tenant = principal.FindFirstValue(TenantReference);
        if (string.IsNullOrWhiteSpace(actor)
            || scope is not ("TENANT" or "PLATFORM")
            || (scope == "TENANT" && string.IsNullOrWhiteSpace(tenant)))
        {
            return null;
        }

        return new VerifiedPlatformIdentity(actor, tenant, scope);
    }
}
