using System.Security.Cryptography;
using System.Text.Json;
using FluentValidation;
using KLOP.Platform.Api;
using KLOP.Platform.Api.Bootstrap;
using KLOP.Platform.Api.Controllers;
using KLOP.Platform.Api.Endpoints.Authentication;
using KLOP.Platform.Api.Endpoints.Notifications;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using KLOP.Platform.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KLOP.Platform.UnitTests;

public sealed class ApiRouteContractTests
{
    private static readonly string[] ExpectedRoutes =
    [
        "GET /health/live",
        "ALL /health/ready",
        "GET /.well-known/jwks.json",
        "GET /api/v1/master/organization-types",
        "GET /api/v1/master/tenant-types",
        "GET /api/v1/public/legal/terms/current",
        "GET /api/v1/public/legal/terms/{documentVersionId:guid}/file",
        "GET /api/v1/platform/legal-documents/permissions",
        "GET /api/v1/platform/legal-documents/",
        "POST /api/v1/platform/legal-documents/",
        "GET /api/v1/platform/legal-documents/{legalDocumentId:guid}",
        "PUT /api/v1/platform/legal-documents/versions/{documentVersionId:guid}",
        "GET /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/preview",
        "POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/submit-for-approval",
        "POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/approve",
        "POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/publish",
        "POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/archive",
        "GET /api/v1/platform/configurations/permissions",
        "GET /api/v1/platform/configurations/catalog",
        "GET /api/v1/platform/configurations/requests",
        "GET /api/v1/platform/configurations/approvals",
        "GET /api/v1/platform/configurations/history",
        "POST /api/v1/platform/configurations/requests",
        "PUT /api/v1/platform/configurations/requests/{requestId:guid}",
        "POST /api/v1/platform/configurations/requests/{requestId:guid}/submit",
        "POST /api/v1/platform/configurations/requests/{requestId:guid}/approval",
        "POST /api/v1/platform/configurations/requests/{requestId:guid}/cancel",
        "POST /api/v1/platform/configurations/requests/{requestId:guid}/apply",
        "POST /api/v1/auth/register",
        "GET /api/v1/auth/registration-policy",
        "POST /api/v1/auth/resend-verification",
        "POST /api/v1/auth/verify-email",
        "POST /api/v1/auth/login",
        "POST /api/v1/auth/refresh",
        "POST /api/v1/auth/logout",
        "GET /api/v1/auth/me",
        "GET /api/v1/onboarding/me",
        "PUT /api/v1/onboarding/personal/draft",
        "PUT /api/v1/onboarding/organization/draft",
        "GET /api/v1/onboarding/organization/requirements",
        "POST /api/v1/onboarding/submit",
        "GET /api/v1/onboarding/{applicationId:long}",
        "GET /api/v1/platform/registrations/summary",
        "GET /api/v1/platform/registrations/permissions",
        "GET /api/v1/platform/registrations/",
        "GET /api/v1/platform/registrations/{registrationApplicationId:long}",
        "GET /api/v1/platform/registrations/{registrationApplicationId:long}/timeline",
        "GET /api/v1/platform/role-permissions/access",
        "GET /api/v1/platform/role-permissions/matrix",
        "GET /api/v1/platform/role-permissions/history",
        "POST /api/v1/platform/role-permissions/changes/validate",
        "POST /api/v1/platform/role-permissions/changes",
        "GET /api/v1/platform/notifications/permissions",
        "GET /api/v1/platform/notifications/templates",
        "POST /api/v1/platform/notifications/templates",
        "GET /api/v1/platform/notifications/templates/{templateId:guid}",
        "PUT /api/v1/platform/notifications/versions/{versionId:guid}",
        "POST /api/v1/platform/notifications/versions/{versionId:guid}/preview",
        "POST /api/v1/platform/notifications/versions/{versionId:guid}/submit",
        "POST /api/v1/platform/notifications/versions/{versionId:guid}/approval",
        "POST /api/v1/platform/notifications/versions/{versionId:guid}/activate",
        "POST /api/v1/platform/notifications/versions/{versionId:guid}/archive",
        "GET /api/v1/platform/notifications/channels",
        "GET /api/v1/platform/notifications/history",
        "GET /api/v1/platform/notifications/settings/readiness",
        "GET /api/v1/tenants/mine",
        "GET /api/v1/tenants/{tenantId:long}/permissions",
        "GET /api/v1/tenants/{tenantId:long}/document-types",
        "GET /api/v1/tenants/{tenantId:long}/document-groups",
        "POST /api/v1/tenants/{tenantId:long}/document-groups",
        "GET /api/v1/tenants/{tenantId:long}/document-groups/{groupId}",
        "PUT /api/v1/tenants/{tenantId:long}/document-groups/{groupId}",
        "PUT /api/v1/tenants/{tenantId:long}/document-groups/{groupId}/documents/{documentId}",
        "DELETE /api/v1/tenants/{tenantId:long}/document-groups/{groupId}/documents/{documentId}",
        "GET /api/v1/tenants/{tenantId:long}/documents",
        "GET /api/v1/tenants/{tenantId:long}/documents/capabilities",
        "GET /api/v1/tenants/{tenantId:long}/documents/upload-policy",
        "POST /api/v1/tenants/{tenantId:long}/documents/uploads",
        "GET /api/v1/tenants/{tenantId:long}/documents/{documentId}",
        "GET /api/v1/tenants/{tenantId:long}/documents/{documentId}/versions",
        "POST /api/v1/tenants/{tenantId:long}/documents/{documentId}/versions",
        "GET /api/v1/tenants/{tenantId:long}/documents/{documentId}/versions/{versionNumber:int}",
        "GET /api/v1/tenants/{tenantId:long}/documents/{documentId}/versions/{versionNumber:int}/reviews",
        "GET /api/v1/tenants/{tenantId:long}/documents/{documentId}/versions/{versionNumber:int}/content",
        "POST /api/v1/tenants/{tenantId:long}/documents/{documentId}/versions/{versionNumber:int}/review",
        "POST /api/v1/tenants/",
        "POST /api/v1/tenants/{tenantId:long}/invitations",
        "POST /api/v1/tenants/memberships/{membershipId:long}/accept",
        "DELETE /api/v1/tenants/{tenantId:long}/memberships/{membershipId:long}",
        "POST /api/v1/tenants/{tenantId:long}/memberships/{membershipId:long}/roles",
        "DELETE /api/v1/tenants/{tenantId:long}/memberships/{membershipId:long}/roles/{roleCode}"
    ];

    [Fact]
    public async Task ControllerRoutesMatchTheMachineReadableRouteAndSecurityBaseline()
    {
        await using var app = BuildControllerApp(platformLegalDocumentAdministrationEnabled: true);
        var endpoints = GetEndpoints(app);

        Assert.Equal(ExpectedRoutes.Select(NormalizeEndpointKey).Order(StringComparer.Ordinal),
            endpoints.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(91, endpoints.Count);

        var anonymousRoutes = ExpectedRoutes.Where(route =>
            route.StartsWith("GET /health/", StringComparison.Ordinal) ||
            route == "ALL /health/ready" ||
            route == "GET /.well-known/jwks.json" ||
            route.StartsWith("GET /api/v1/master/", StringComparison.Ordinal) ||
            route.StartsWith("GET /api/v1/public/legal/terms/", StringComparison.Ordinal) ||
            route == "GET /api/v1/public/legal/terms/current" ||
            route == "GET /api/v1/auth/registration-policy" ||
            route.StartsWith("POST /api/v1/auth/", StringComparison.Ordinal) &&
            !route.EndsWith("/logout", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);

        foreach (var route in ExpectedRoutes)
        {
            var metadata = GetEndpoint(endpoints, route).Metadata;
            if (anonymousRoutes.Contains(route))
            {
                Assert.NotEmpty(metadata.GetOrderedMetadata<IAllowAnonymous>());
                Assert.Empty(metadata.GetOrderedMetadata<IAuthorizeData>());
            }
            else
            {
                Assert.True(metadata.GetOrderedMetadata<IAuthorizeData>().Any(),
                    $"Expected authorization metadata on {route}.");
                Assert.Empty(metadata.GetOrderedMetadata<IAllowAnonymous>());
            }
        }

        foreach (var route in ExpectedRoutes.Where(route => route.Contains("/auth/", StringComparison.Ordinal)))
            Assert.NotNull(GetEndpoint(endpoints, route).Metadata.GetMetadata<IEndpointSummaryMetadata>());

        var expectedPermissions = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["GET /api/v1/platform/legal-documents/"] = [PlatformLegalDocumentPermissions.Read],
            ["GET /api/v1/platform/legal-documents/{legalDocumentId:guid}"] = [PlatformLegalDocumentPermissions.Read],
            ["POST /api/v1/platform/legal-documents/"] =
                [PlatformLegalDocumentPermissions.Read, PlatformLegalDocumentPermissions.DraftCreate],
            ["PUT /api/v1/platform/legal-documents/versions/{documentVersionId:guid}"] =
                [PlatformLegalDocumentPermissions.Read, PlatformLegalDocumentPermissions.DraftEdit],
            ["GET /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/preview"] =
                [PlatformLegalDocumentPermissions.Read, PlatformLegalDocumentPermissions.DraftPreview],
            ["POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/submit-for-approval"] =
                [PlatformLegalDocumentPermissions.Read, PlatformLegalDocumentPermissions.Submit],
            ["POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/approve"] =
                [PlatformLegalDocumentPermissions.Read, PlatformLegalDocumentPermissions.Approve],
            ["POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/publish"] =
                [PlatformLegalDocumentPermissions.Read, PlatformLegalDocumentPermissions.Publish],
            ["POST /api/v1/platform/legal-documents/versions/{documentVersionId:guid}/archive"] =
                [PlatformLegalDocumentPermissions.Read, PlatformLegalDocumentPermissions.Archive],
            ["GET /api/v1/platform/registrations/summary"] = [PlatformRegistrationPermissions.Read],
            ["GET /api/v1/platform/registrations/"] = [PlatformRegistrationPermissions.Read],
            ["GET /api/v1/platform/registrations/{registrationApplicationId:long}"] =
                [PlatformRegistrationPermissions.Read],
            ["GET /api/v1/platform/registrations/{registrationApplicationId:long}/timeline"] =
                [PlatformRegistrationPermissions.Read],
            ["GET /api/v1/platform/role-permissions/matrix"] = [RolePermissionMatrixPermissions.Read],
            ["GET /api/v1/platform/role-permissions/history"] = [RolePermissionMatrixPermissions.Read],
            ["POST /api/v1/platform/role-permissions/changes/validate"] =
                [RolePermissionMatrixPermissions.Update],
            ["POST /api/v1/platform/role-permissions/changes"] = [RolePermissionMatrixPermissions.Update],
            ["GET /api/v1/platform/notifications/templates"] = [NotificationPermissions.Read],
            ["POST /api/v1/platform/notifications/templates"] = [NotificationPermissions.DraftCreate],
            ["GET /api/v1/platform/notifications/templates/{templateId:guid}"] = [NotificationPermissions.Read],
            ["PUT /api/v1/platform/notifications/versions/{versionId:guid}"] = [NotificationPermissions.DraftEdit],
            ["POST /api/v1/platform/notifications/versions/{versionId:guid}/preview"] = [NotificationPermissions.Preview],
            ["POST /api/v1/platform/notifications/versions/{versionId:guid}/submit"] = [NotificationPermissions.Submit],
            ["POST /api/v1/platform/notifications/versions/{versionId:guid}/approval"] = [NotificationPermissions.Approve],
            ["POST /api/v1/platform/notifications/versions/{versionId:guid}/activate"] = [NotificationPermissions.Activate],
            ["POST /api/v1/platform/notifications/versions/{versionId:guid}/archive"] = [NotificationPermissions.Archive],
            ["GET /api/v1/platform/notifications/channels"] = [NotificationPermissions.Read],
            ["GET /api/v1/platform/notifications/history"] = [NotificationPermissions.History],
            ["GET /api/v1/platform/notifications/settings/readiness"] = [NotificationPermissions.SettingsRead],
            ["GET /api/v1/platform/configurations/catalog"] = [SystemConfigurationPermissions.Read],
            ["GET /api/v1/platform/configurations/requests"] = [SystemConfigurationPermissions.Read],
            ["GET /api/v1/platform/configurations/approvals"] = [SystemConfigurationPermissions.Approve],
            ["GET /api/v1/platform/configurations/history"] = [SystemConfigurationPermissions.History],
            ["POST /api/v1/platform/configurations/requests"] = [SystemConfigurationPermissions.RequestCreate],
            ["PUT /api/v1/platform/configurations/requests/{requestId:guid}"] =
                [SystemConfigurationPermissions.RequestEdit],
            ["POST /api/v1/platform/configurations/requests/{requestId:guid}/submit"] =
                [SystemConfigurationPermissions.Submit],
            ["POST /api/v1/platform/configurations/requests/{requestId:guid}/approval"] =
                [SystemConfigurationPermissions.Approve],
            ["POST /api/v1/platform/configurations/requests/{requestId:guid}/cancel"] =
                [SystemConfigurationPermissions.Cancel],
            ["POST /api/v1/platform/configurations/requests/{requestId:guid}/apply"] =
                [SystemConfigurationPermissions.Apply]
        };

        foreach (var (route, expected) in expectedPermissions)
        {
            var actual = GetEndpoint(endpoints, route).Metadata.GetOrderedMetadata<PlatformPermissionAttribute>()
                .Select(attribute => attribute.PermissionCode)
                .ToArray();
            Assert.Equal(expected, actual);
        }

        var provider = app.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        foreach (var permissionCode in expectedPermissions.Values.SelectMany(codes => codes).Distinct())
        {
            var policy = await provider.GetPolicyAsync(PlatformPermissionPolicyProvider.GetPolicyName(permissionCode));
            Assert.NotNull(policy);
            Assert.Contains(policy.Requirements.OfType<PlatformPermissionRequirement>(),
                requirement => requirement.PermissionCode == permissionCode);
        }

        var rateLimitedRoutes = new[]
        {
            "GET /api/v1/auth/registration-policy",
            "POST /api/v1/auth/register",
            "POST /api/v1/auth/resend-verification",
            "POST /api/v1/auth/verify-email",
            "POST /api/v1/auth/login",
            "POST /api/v1/auth/refresh"
        };
        foreach (var route in rateLimitedRoutes)
            Assert.Contains(GetEndpoint(endpoints, route).Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>(),
                metadata => metadata.PolicyName == "auth");

        var upload = GetEndpoint(endpoints, "POST /api/v1/platform/legal-documents/");
        Assert.Equal(52_690_432,
            upload.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize);
        Assert.Equal(typeof(IFormCollection), upload.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType);
        Assert.Equal(["multipart/form-data"], upload.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes);

        var loginResponses = GetEndpoint(endpoints, "POST /api/v1/auth/login").Metadata
            .GetOrderedMetadata<ProducesResponseTypeAttribute>()
            .Select(metadata => metadata.StatusCode);
        Assert.Contains(StatusCodes.Status401Unauthorized, loginResponses);
        Assert.Contains(StatusCodes.Status429TooManyRequests, loginResponses);

        var registration = GetEndpoint(endpoints, "POST /api/v1/auth/register");
        var registrationResponses = registration.Metadata.GetOrderedMetadata<ProducesResponseTypeAttribute>()
            .Select(metadata => metadata.StatusCode);
        Assert.Contains(StatusCodes.Status202Accepted, registrationResponses);
        Assert.Contains(StatusCodes.Status400BadRequest, registrationResponses);
        Assert.Contains(StatusCodes.Status429TooManyRequests, registrationResponses);
        Assert.Equal(typeof(TermsRequiredRegistrationRequest),
            registration.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType);
    }

    [Fact]
    public async Task PlatformLegalDocumentRoutesAreOmittedUnlessExplicitlyEnabled()
    {
        await using var app = BuildControllerApp(platformLegalDocumentAdministrationEnabled: false);
        Assert.DoesNotContain(GetEndpoints(app).Keys,
            route => route.Contains("/platform/legal-documents", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, typeof(TermsRequiredRegistrationRequest))]
    [InlineData(true, typeof(DirectRegistrationRequest))]
    public async Task RegistrationActionUsesOnlyTheConfiguredRequestContract(
        bool bypassEnabled,
        Type expectedRequestType)
    {
        await using var app = BuildControllerApp(
            platformLegalDocumentAdministrationEnabled: true,
            developmentTermsBypassEnabled: bypassEnabled);

        var endpoint = GetEndpoint(GetEndpoints(app), "POST /api/v1/auth/register");
        Assert.Equal(expectedRequestType, endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType);
    }

    [Fact]
    public async Task FluentValidationErrorsKeepTheExistingProblemEnvelope()
    {
        var settings = TestSettings();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IValidator<RegistrationRequest>>(new RegistrationRequestValidator(settings))
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Request.Path = "/api/v1/auth/register";
        httpContext.Response.Body = new MemoryStream();
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var filterContext = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>
        {
            ["request"] = new RegistrationRequest("invalid-email", "", "")
        }, new object());
        var nextCalled = false;

        await new ValidationFilter().OnActionExecutionAsync(filterContext, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(actionContext, [], new object()));
        });

        Assert.False(nextCalled);
        await Assert.IsType<ApiIResultActionResult>(filterContext.Result).ExecuteResultAsync(actionContext);
        Assert.Equal(StatusCodes.Status400BadRequest, httpContext.Response.StatusCode);
        httpContext.Response.Body.Position = 0;
        using var response = await JsonDocument.ParseAsync(httpContext.Response.Body);
        Assert.Equal("VALIDATION_FAILED", response.RootElement.GetProperty("title").GetString());
        var errors = response.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty(nameof(RegistrationRequest.Email), out _));
        Assert.True(errors.TryGetProperty(nameof(RegistrationRequest.DisplayName), out _));
        Assert.True(errors.TryGetProperty(nameof(RegistrationRequest.Password), out _));
    }

    [Fact]
    public async Task ModelBindingErrorsUseSafeValidationResponses()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/v1/auth/login";
        httpContext.Response.Body = new MemoryStream();
        httpContext.RequestServices = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor(),
            new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary());
        actionContext.ModelState.AddModelError("Password", "Submitted value was secret.");

        var result = ValidationFilter.InvalidModelState(actionContext);
        await result.ExecuteResultAsync(actionContext);

        Assert.Equal(StatusCodes.Status400BadRequest, httpContext.Response.StatusCode);
        httpContext.Response.Body.Position = 0;
        using var response = await JsonDocument.ParseAsync(httpContext.Response.Body);
        Assert.Equal("VALIDATION_FAILED", response.RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("secret", response.RootElement.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static WebApplication BuildControllerApp(
        bool platformLegalDocumentAdministrationEnabled,
        bool developmentTermsBypassEnabled = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddHealthChecks();
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PlatformPermissionPolicyProvider>();
        builder.Services.AddSingleton(new KeyMaterial(RSA.Create(3072), "route-contract-test"));
        builder.Services.AddSingleton<IPlatformRepository>(_ => throw new InvalidOperationException());
        builder.Services.AddSingleton<IPlatformPermissionRepository>(_ => throw new InvalidOperationException());
        builder.Services.AddSingleton<IPlatformRuntimeSettings>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<AuthenticationService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<TenantManagementService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<TenantPermissionDiscoveryService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<LegalTermsService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<LegalDocumentsService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<OnboardingService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<PlatformRegistrationPermissionService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<PlatformRegistrationService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<RolePermissionMatrixService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<NotificationManagementService>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<SystemConfigurationService>(_ => throw new InvalidOperationException());
        builder.Services.AddControllers(options =>
            {
                options.Conventions.Add(new PlatformApiControllerConvention(
                    developmentTermsBypassEnabled, platformLegalDocumentAdministrationEnabled));
            })
            .AddApplicationPart(typeof(AuthenticationController).Assembly);
        var app = builder.Build();
        app.MapControllers().AddPlatformControllerMetadata();
        return app;
    }

    private static Dictionary<string, RouteEndpoint> GetEndpoints(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .ToDictionary(
                endpoint =>
                {
                    var method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.SingleOrDefault()
                        ?? "ALL";
                    return NormalizeEndpointKey($"{method} {GetRoute(endpoint)}");
                },
                endpoint => endpoint,
                StringComparer.Ordinal);

    private static RouteEndpoint GetEndpoint(
        IReadOnlyDictionary<string, RouteEndpoint> endpoints,
        string route) => endpoints[NormalizeEndpointKey(route)];

    private static string NormalizeEndpointKey(string route)
    {
        var separator = route.IndexOf(' ');
        var method = route[..separator];
        var path = route[(separator + 1)..];
        if (path.Length > 1)
            path = path.TrimEnd('/');
        return $"{method} {path}";
    }

    private static string GetRoute(RouteEndpoint endpoint)
    {
        var route = endpoint.RoutePattern.RawText ?? "/" +
            string.Join("/", endpoint.RoutePattern.PathSegments.Select(segment => string.Concat(
                segment.Parts.Select(part => part switch
                {
                    RoutePatternLiteralPart literal => literal.Content,
                    RoutePatternParameterPart parameter =>
                        $"{{{parameter.Name}{string.Concat(parameter.ParameterPolicies.Select(policy => $":{policy.Content}"))}{(parameter.IsOptional ? "?" : "")}}}",
                    _ => throw new InvalidOperationException($"Unsupported route pattern part: {part.GetType().Name}.")
                }))));
        return route.StartsWith("/", StringComparison.Ordinal) ? route : $"/{route}";
    }

    private static RuntimeSettings TestSettings(bool developmentTermsBypassEnabled = false) =>
        new("https://issuer.example", "klop-test", "https://app.example", 15, 30,
            5, 12, 24, 30, 30, "smtp.example", 25, "no-reply@example.com", true, null, null, null,
            LegalConsentEnforcement: !developmentTermsBypassEnabled,
            DevelopmentTermsBypassEnabled: developmentTermsBypassEnabled);
}
