using System.Reflection;
using System.Security.Claims;
using KLOP.Core.Api.Authorization;
using KLOP.Core.Api.Controllers;
using KLOP.Core.Application.Features.Identity;
using KLOP.Core.Contracts.Api;
using KLOP.Core.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.UnitTests;

public sealed class AuthorizationAndArchitectureTests
{
    [Fact]
    public async Task PermissionRequirementDeniesMissingMappingAndAllowsGrantedClaim()
    {
        var requirement = new PermissionRequirement(CorePermissions.ConfigurationManage);
        var handler = new PermissionAuthorizationHandler();
        var denied = new AuthorizationHandlerContext(
            [requirement],
            new ClaimsPrincipal(new ClaimsIdentity("api-key")),
            null);
        var allowed = new AuthorizationHandlerContext(
            [requirement],
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("permission", CorePermissions.ConfigurationManage)],
                "api-key")),
            null);

        await handler.HandleAsync(denied);
        await handler.HandleAsync(allowed);

        Assert.False(denied.HasSucceeded);
        Assert.True(allowed.HasSucceeded);
    }

    [Fact]
    public void CleanArchitectureProjectReferencesPointInward()
    {
        AssertNoReference(typeof(ApiKeyCredential).Assembly, "KLOP.Core.Application", "KLOP.Core.Infrastructure", "KLOP.Core.Api");
        AssertNoReference(typeof(AuthenticatedServiceAccount).Assembly, "KLOP.Core.Infrastructure", "KLOP.Core.Api");
        AssertNoReference(typeof(ServiceAccountResponse).Assembly, "KLOP.Core.Domain", "KLOP.Core.Application", "KLOP.Core.Infrastructure", "KLOP.Core.Api");
    }

    [Fact]
    public void ControllersExposeExpectedVersionedAttributeRoutes()
    {
        var controllers = typeof(SystemController).Assembly.DefinedTypes
            .Where(type => type.IsClass && !type.IsAbstract && type.IsDefined(typeof(ApiControllerAttribute), true))
            .ToArray();

        Assert.Contains(controllers, type => type == typeof(SystemController));
        Assert.Contains(controllers, type => type == typeof(ServiceAccountsController));
        Assert.Contains(controllers, type => type == typeof(ConfigurationsController));
        Assert.Equal("api/v1/system", typeof(SystemController).GetCustomAttribute<RouteAttribute>()?.Template);
        Assert.Contains(typeof(SystemController).GetMethods().SelectMany(
            method => method.GetCustomAttributes<HttpGetAttribute>()),
            route => route.Template == "health");
        Assert.Contains(typeof(SystemController).GetMethods().SelectMany(
            method => method.GetCustomAttributes<HttpGetAttribute>()),
            route => route.Template == "readiness");
        Assert.Contains(typeof(SystemController).GetMethods().SelectMany(
            method => method.GetCustomAttributes<HttpGetAttribute>()),
            route => route.Template == "version");
        Assert.Contains(typeof(ServiceAccountsController).GetMethods().SelectMany(
            method => method.GetCustomAttributes<HttpGetAttribute>()),
            route => route.Template == "me");
    }

    [Fact]
    public void ApiSourceContainsNoMinimalApiMappings()
    {
        var projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var apiSource = Path.Combine(projectRoot, "src", "KLOP.Core.Api");
        var sourceFiles = Directory.EnumerateFiles(apiSource, "*.cs", SearchOption.AllDirectories);
        var forbiddenMappings = new System.Text.RegularExpressions.Regex(
            @"\bMap(?:Get|Post|Put|Delete|Group|Path)\s*\(",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        Assert.All(sourceFiles, file =>
            Assert.DoesNotMatch(forbiddenMappings, File.ReadAllText(file)));
    }

    private static void AssertNoReference(Assembly assembly, params string[] forbiddenNames)
    {
        var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToArray();
        foreach (var forbiddenName in forbiddenNames)
        {
            Assert.DoesNotContain(forbiddenName, references);
        }
    }
}
