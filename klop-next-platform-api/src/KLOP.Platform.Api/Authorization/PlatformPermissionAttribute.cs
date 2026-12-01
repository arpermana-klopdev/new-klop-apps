using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace KLOP.Platform.Api;

public sealed class PlatformPermissionAttribute : AuthorizeAttribute
{
    public PlatformPermissionAttribute(string permissionCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        PermissionCode = permissionCode;
        Policy = PlatformPermissionPolicyProvider.GetPolicyName(permissionCode);
    }

    public string PermissionCode { get; }
}

public sealed class PlatformPermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    private const string PolicyPrefix = "PlatformPermission:";

    public static string GetPolicyName(string permissionCode) => $"{PolicyPrefix}{permissionCode}";

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal) &&
            policyName.Length > PolicyPrefix.Length)
        {
            var permissionCode = policyName[PolicyPrefix.Length..];
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PlatformPermissionRequirement(permissionCode))
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        return base.GetPolicyAsync(policyName);
    }
}
