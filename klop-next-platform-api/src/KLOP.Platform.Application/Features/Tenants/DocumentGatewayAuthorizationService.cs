using System.Globalization;
using System.Security.Claims;

namespace KLOP.Platform.Application;

public enum DocumentGatewayAction
{
    Read,
    Upload,
    GroupManage,
    Preview,
    Review
}

public sealed class DocumentGatewayAuthorizationOptions
{
    // Approval includes the permission mapping, atomic active-tenant enforcement, and a unique stable namespace.
    public bool MappingApproved { get; init; }
    public string DeploymentNamespace { get; init; } = "";
}

public sealed record DocumentGatewayReferences(string TenantReference, string ActorReference);

public sealed class DocumentGatewayAuthorizationService(
    IPlatformRepository repository,
    DocumentGatewayAuthorizationOptions options)
{
    public async Task<DocumentGatewayReferences?> Authorize(
        ClaimsPrincipal principal, long tenantId, DocumentGatewayAction action,
        CancellationToken cancellationToken)
    {
        var permission = action switch
        {
            DocumentGatewayAction.Read => "document.read",
            DocumentGatewayAction.Upload => "document.upload",
            DocumentGatewayAction.GroupManage => "document.group.manage",
            DocumentGatewayAction.Preview => "document.preview",
            DocumentGatewayAction.Review => "document.review",
            _ => null
        };
        if (!options.MappingApproved || !ValidNamespace(options.DeploymentNamespace) ||
            tenantId <= 0 || permission is null || principal is null)
            return null;

        var identities = principal.Identities.Where(identity => identity.IsAuthenticated).ToArray();
        if (identities.Length != 1)
            return null;

        var subjects = identities[0].FindAll("sub").ToArray();
        var sessions = identities[0].FindAll("sid").ToArray();
        if (subjects.Length != 1 || sessions.Length != 1 ||
            !long.TryParse(subjects[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var userId) ||
            userId <= 0 || !Guid.TryParse(sessions[0].Value, out var sessionId) || sessionId == Guid.Empty)
            return null;

        await repository.ValidateSession(userId, sessionId, tenantId, permission, cancellationToken);
        var tenants = await repository.MyTenants(userId, cancellationToken);
        if (!tenants.Any(tenant => tenant.TenantId == tenantId &&
            string.Equals(tenant.TenantStatusCode, "ACTIVE", StringComparison.Ordinal) &&
            string.Equals(tenant.MembershipStatusCode, "ACTIVE", StringComparison.Ordinal)))
            return null;

        return new DocumentGatewayReferences(
            $"platform:{options.DeploymentNamespace}:tenant:{tenantId.ToString(CultureInfo.InvariantCulture)}",
            $"platform:{options.DeploymentNamespace}:user:{userId.ToString(CultureInfo.InvariantCulture)}");
    }

    private static bool ValidNamespace(string? value) =>
        value is { Length: >= 1 and <= 64 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
}
