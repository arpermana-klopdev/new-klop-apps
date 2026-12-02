using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace KLOP.Core.Api.Authentication;

public sealed class PlatformIdentityClaimsTransformation(
    IHttpContextAccessor httpContextAccessor,
    IPlatformIdentityAssertionVerifier assertionVerifier) : IClaimsTransformation
{
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (VerifiedPlatformIdentityClaims.FromPrincipal(principal) is not null)
        {
            return Task.FromResult(principal);
        }

        var assertion = httpContextAccessor.HttpContext?.Request.Headers["X-Klop-Platform-Identity"].ToString();
        var verified = assertionVerifier.Verify(assertion, principal);
        if (verified is null)
        {
            return Task.FromResult(principal);
        }

        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(VerifiedPlatformIdentityClaims.ActorReference, verified.ActorReference));
        identity.AddClaim(new Claim(VerifiedPlatformIdentityClaims.ScopeCode, verified.ScopeCode));
        if (verified.TenantReference is not null)
        {
            identity.AddClaim(new Claim(VerifiedPlatformIdentityClaims.TenantReference, verified.TenantReference));
        }

        var transformed = new ClaimsPrincipal(principal.Identities);
        transformed.AddIdentity(identity);
        return Task.FromResult(transformed);
    }
}
