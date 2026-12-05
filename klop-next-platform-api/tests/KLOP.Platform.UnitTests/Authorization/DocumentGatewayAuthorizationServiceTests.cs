using System.Reflection;
using System.Security.Claims;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Xunit;

namespace KLOP.Platform.UnitTests;

public sealed class DocumentGatewayAuthorizationServiceTests
{
    private static readonly Guid SessionId = Guid.Parse("2477735e-e540-4f82-b783-2c2b9c3d53a4");

    [Theory]
    [InlineData(DocumentGatewayAction.Read, "document.read")]
    [InlineData(DocumentGatewayAction.Upload, "document.upload")]
    [InlineData(DocumentGatewayAction.GroupManage, "document.group.manage")]
    [InlineData(DocumentGatewayAction.Preview, "document.preview")]
    [InlineData(DocumentGatewayAction.Review, "document.review")]
    public async Task EachActionUsesFreshDatabaseValidationAndCanonicalReferences(
        DocumentGatewayAction action, string permission)
    {
        var (repository, stub) = Repository();
        var service = Service(repository, approved: true);
        using var cts = new CancellationTokenSource();

        var first = await service.Authorize(Principal(), 73, action, cts.Token);
        var second = await service.Authorize(Principal(), 73, action, cts.Token);

        Assert.Equal(new DocumentGatewayReferences("platform:installation-1:tenant:73", "platform:installation-1:user:41"), first);
        Assert.Equal(first, second);
        Assert.Equal(2, stub.Validations.Count);
        Assert.All(stub.Validations, request =>
            Assert.Equal((41L, SessionId, 73L, permission, cts.Token), request));
        Assert.Equal(2, stub.TenantReads);
        Assert.Equal(cts.Token, stub.LastTenantCancellation);
    }

    [Fact]
    public async Task MappingIsNotApprovedByDefault()
    {
        var (repository, stub) = Repository();
        var service = new DocumentGatewayAuthorizationService(repository,
            new() { DeploymentNamespace = "installation-1" });
        Assert.Null(await service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        Assert.Empty(stub.Validations);
        Assert.Equal(0, stub.TenantReads);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad:namespace")]
    [InlineData(" space")]
    [InlineData("é")]
    public async Task InvalidOrMissingDeploymentNamespaceFailsClosed(string deploymentNamespace)
    {
        var (repository, stub) = Repository();
        var service = new DocumentGatewayAuthorizationService(repository,
            new() { MappingApproved = true, DeploymentNamespace = deploymentNamespace });
        Assert.Null(await service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        Assert.Empty(stub.Validations);
    }

    [Fact]
    public async Task NamespaceLengthIsBoundedAndReferencesFitCoreLimits()
    {
        var (repository, stub) = Repository();
        var tooLong = new DocumentGatewayAuthorizationService(repository,
            new() { MappingApproved = true, DeploymentNamespace = new string('a', 65) });
        Assert.Null(await tooLong.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        Assert.Empty(stub.Validations);

        stub.Tenants = [new TenantSummary
        {
            TenantId = long.MaxValue, TenantStatusCode = "ACTIVE", MembershipStatusCode = "ACTIVE"
        }];
        var valid = new DocumentGatewayAuthorizationService(repository,
            new() { MappingApproved = true, DeploymentNamespace = new string('a', 64) });
        var result = await valid.Authorize(Principal(long.MaxValue.ToString()), long.MaxValue,
            DocumentGatewayAction.Read, default);
        Assert.NotNull(result);
        Assert.True(result.TenantReference.Length < 128);
        Assert.True(result.ActorReference.Length < 128);
    }

    [Fact]
    public async Task InstallationsSharingCoreHaveDistinctReferencesForTheSameNumericIds()
    {
        var (repository, _) = Repository();
        var first = new DocumentGatewayAuthorizationService(repository,
            new() { MappingApproved = true, DeploymentNamespace = "installation-a" });
        var second = new DocumentGatewayAuthorizationService(repository,
            new() { MappingApproved = true, DeploymentNamespace = "installation-b" });
        var firstReferences = await first.Authorize(Principal(), 73, DocumentGatewayAction.Read, default);
        var secondReferences = await second.Authorize(Principal(), 73, DocumentGatewayAction.Read, default);
        Assert.NotEqual(firstReferences!.TenantReference, secondReferences!.TenantReference);
        Assert.NotEqual(firstReferences.ActorReference, secondReferences.ActorReference);
    }

    [Theory]
    [InlineData("PENDING", "ACTIVE")]
    [InlineData("SUSPENDED", "ACTIVE")]
    [InlineData("ACTIVE", "INVITED")]
    [InlineData("ACTIVE", "REMOVED")]
    [InlineData("active", "ACTIVE")]
    public async Task TenantAndMembershipMustBothBeActive(string tenantStatus, string membershipStatus)
    {
        var (repository, stub) = Repository();
        stub.Tenants = [new TenantSummary
        {
            TenantId = 73, TenantStatusCode = tenantStatus, MembershipStatusCode = membershipStatus
        }];
        Assert.Null(await Service(repository, true).Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
    }

    [Fact]
    public async Task TenantMustMatchAndStatusIsRecheckedForEveryRequest()
    {
        var (repository, stub) = Repository();
        var service = Service(repository, true);
        Assert.NotNull(await service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        stub.Tenants = [new TenantSummary
        {
            TenantId = 74, TenantStatusCode = "ACTIVE", MembershipStatusCode = "ACTIVE"
        }];
        Assert.Null(await service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        Assert.Equal(2, stub.Validations.Count);
    }

    [Fact]
    public async Task DatabaseDenialAndFailuresNeverReturnReferences()
    {
        var (repository, stub) = Repository();
        stub.ValidationError = new InvalidOperationException("revoked session or permission denied");
        var service = Service(repository, true);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        Assert.Equal(0, stub.TenantReads);

        stub.ValidationError = null;
        stub.TenantError = new InvalidOperationException("database unavailable");
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
    }

    [Fact]
    public async Task SessionRevokedAfterEarlierSuccessIsRevalidated()
    {
        var (repository, stub) = Repository();
        var service = Service(repository, true);
        Assert.NotNull(await service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        stub.ValidationError = new InvalidOperationException("session revoked");
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Authorize(Principal(), 73, DocumentGatewayAction.Read, default));
        Assert.Equal(2, stub.Validations.Count);
        Assert.Equal(1, stub.TenantReads);
    }

    [Fact]
    public async Task InvalidPrincipalTenantAndActionFailClosedWithoutDatabaseAccess()
    {
        var (repository, stub) = Repository();
        var service = Service(repository, true);
        var invalidPrincipals = new[]
        {
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "41"), new Claim("sid", SessionId.ToString())])),
            Principal("0"), Principal("-1"), Principal(" 41"), Principal("41", Guid.Empty.ToString()),
            Principal("41", "invalid"),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "41"), new Claim("sub", "42"),
                new Claim("sid", SessionId.ToString())], "test")),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "41"), new Claim("sid", SessionId.ToString()),
                new Claim("sid", Guid.NewGuid().ToString())], "test")),
            new ClaimsPrincipal(new[] { (ClaimsIdentity)Principal().Identity!, (ClaimsIdentity)Principal().Identity! })
        };
        foreach (var principal in invalidPrincipals)
            Assert.Null(await service.Authorize(principal, 73, DocumentGatewayAction.Read, default));
        Assert.Null(await service.Authorize(Principal(), 0, DocumentGatewayAction.Read, default));
        Assert.Null(await service.Authorize(Principal(), 73, (DocumentGatewayAction)999, default));
        Assert.Empty(stub.Validations);
    }

    [Fact]
    public async Task RoleClaimsCannotBypassDatabasePermissionChecks()
    {
        var (repository, stub) = Repository();
        stub.ValidationError = new InvalidOperationException("permission denied");
        var principal = Principal();
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(ClaimTypes.Role, "OWNER"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Service(repository, true).Authorize(principal, 73, DocumentGatewayAction.Upload, default));
        Assert.Single(stub.Validations);
    }

    private static ClaimsPrincipal Principal(string userId = "41", string? sessionId = null) =>
        new(new ClaimsIdentity([new Claim("sub", userId), new Claim("sid", sessionId ?? SessionId.ToString())], "test"));

    private static DocumentGatewayAuthorizationService Service(IPlatformRepository repository, bool approved) =>
        new(repository, new DocumentGatewayAuthorizationOptions
        {
            MappingApproved = approved, DeploymentNamespace = "installation-1"
        });

    private static (IPlatformRepository Repository, RepositoryStub Stub) Repository()
    {
        var repository = DispatchProxy.Create<IPlatformRepository, RepositoryStub>();
        return (repository, (RepositoryStub)repository);
    }

    public class RepositoryStub : DispatchProxy
    {
        public List<(long, Guid, long, string, CancellationToken)> Validations { get; } = [];
        public int TenantReads { get; private set; }
        public CancellationToken LastTenantCancellation { get; private set; }
        public Exception? ValidationError { get; set; }
        public Exception? TenantError { get; set; }
        public IReadOnlyList<TenantSummary> Tenants { get; set; } =
            [new TenantSummary { TenantId = 73, TenantStatusCode = "ACTIVE", MembershipStatusCode = "ACTIVE" }];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            args ??= [];
            if (targetMethod?.Name == nameof(IPlatformRepository.ValidateSession))
            {
                Validations.Add(((long)args[0]!, (Guid)args[1]!, (long)args[2]!, (string)args[3]!,
                    (CancellationToken)args[4]!));
                return ValidationError is null ? Task.CompletedTask : Task.FromException(ValidationError);
            }
            if (targetMethod?.Name == nameof(IPlatformRepository.MyTenants))
            {
                TenantReads++;
                LastTenantCancellation = (CancellationToken)args[1]!;
                return TenantError is null
                    ? Task.FromResult(Tenants)
                    : Task.FromException<IReadOnlyList<TenantSummary>>(TenantError);
            }
            throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
