using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using KLOP.Platform.Api.Controllers;
using KLOP.Platform.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace KLOP.Platform.UnitTests;

public sealed class TenantDocumentOpenApiParityTests
{
    [Fact]
    public void ArtifactMatchesControllerRoutesAndSuccessResponses()
    {
        using var document = ReadArtifact();
        var root = document.RootElement;
        var paths = root.GetProperty("paths");
        var controller = typeof(TenantDocumentsController);
        Assert.NotNull(controller.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal("bearer", root.GetProperty("components").GetProperty("securitySchemes")
            .GetProperty("Bearer").GetProperty("scheme").GetString());
        Assert.True(root.GetProperty("security")[0].TryGetProperty("Bearer", out _));

        var prefix = controller.GetCustomAttribute<RouteAttribute>()!.Template!;
        var routes = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>()
                .SelectMany(attribute => attribute.HttpMethods.Select(verb => (method, attribute, verb))))
            .ToArray();
        var documented = new HashSet<string>();
        foreach (var (method, attribute, verb) in routes)
        {
            var path = "/" + Regex.Replace(prefix + "/" + attribute.Template, @":(?:long|int)(?=\})", "");
            var operation = paths.GetProperty(path).GetProperty(verb.ToLowerInvariant());
            Assert.False(string.IsNullOrEmpty(operation.GetProperty("x-required-permission").GetString()));
            Assert.True(operation.GetProperty("responses").TryGetProperty("default", out _));
            foreach (var response in method.GetCustomAttributes<ProducesResponseTypeAttribute>()
                         .Where(response => response.StatusCode is >= 200 and < 300))
            {
                Assert.True(operation.GetProperty("responses").TryGetProperty(response.StatusCode.ToString(), out _),
                    $"{verb} {path}: missing {response.StatusCode}");
                if (response.Type is { IsGenericType: true } type &&
                    type.GetGenericTypeDefinition() == typeof(ApiEnvelope<>))
                {
                    var responseNode = Resolve(root, operation.GetProperty("responses").GetProperty(response.StatusCode.ToString()));
                    var schema = responseNode.GetProperty("content").GetProperty("application/json").GetProperty("schema");
                    Assert.Equal("#/components/schemas/Success", schema.GetProperty("allOf")[0].GetProperty("$ref").GetString());
                    var data = schema.GetProperty("allOf")[1].GetProperty("properties").GetProperty("data");
                    var model = type.GetGenericArguments()[0];
                    if (model.IsGenericType && model.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
                    {
                        Assert.Equal("array", data.GetProperty("type").GetString());
                        data = data.GetProperty("items");
                        model = model.GetGenericArguments()[0];
                    }
                    var expectedName = model.Name["Gateway".Length..];
                    Assert.Equal($"#/components/schemas/{expectedName}", data.GetProperty("$ref").GetString());
                }
            }
            documented.Add($"{verb.ToLowerInvariant()} {path}");
        }

        static JsonElement Resolve(JsonElement document, JsonElement value)
        {
            if (!value.TryGetProperty("$ref", out var reference)) return value;
            foreach (var segment in reference.GetString()!.Split('/').Skip(1))
                document = document.GetProperty(segment);
            return document;
        }

        var artifactRoutes = paths.EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Where(property => property.Name is "get" or "post" or "put" or "delete" or "patch")
                .Select(operation => $"{operation.Name} {path.Name}"))
            .ToHashSet();
        Assert.Equal(routes.Length, documented.Count);
        Assert.True(documented.SetEquals(artifactRoutes));
    }

    [Fact]
    public void ArtifactModelsMatchGatewayDtosAndMultipartFields()
    {
        using var document = ReadArtifact();
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var models = new Dictionary<string, Type>
        {
            ["Capabilities"] = typeof(GatewayCapabilities),
            ["UploadPolicy"] = typeof(GatewayUploadPolicy),
            ["SaveGroup"] = typeof(GatewaySaveGroup),
            ["UpdateGroup"] = typeof(GatewayUpdateGroup),
            ["ReviewRequest"] = typeof(GatewayReviewRequest),
            ["DocumentType"] = typeof(GatewayDocumentType),
            ["DocumentGroup"] = typeof(GatewayDocumentGroup),
            ["Document"] = typeof(GatewayDocument),
            ["DocumentVersion"] = typeof(GatewayDocumentVersion),
            ["Review"] = typeof(GatewayReview),
            ["UploadItem"] = typeof(GatewayUploadItem),
            ["UploadBatch"] = typeof(GatewayUploadBatch)
        };
        foreach (var (name, type) in models)
            Assert.Equal(type.GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).Order(),
                schemas.GetProperty(name).GetProperty("properties").EnumerateObject().Select(p => p.Name).Order());

        Assert.Equal(typeof(GatewayBatchForm).GetProperties().Select(p => p.Name).Order(),
            schemas.GetProperty("BatchUpload").GetProperty("properties").EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(typeof(GatewayVersionForm).GetProperties().Select(p => p.Name).Order(),
            schemas.GetProperty("VersionUpload").GetProperty("properties").EnumerateObject().Select(p => p.Name).Order());
        var key = document.RootElement.GetProperty("components").GetProperty("parameters").GetProperty("IdempotencyKey");
        Assert.True(key.GetProperty("required").GetBoolean());
        Assert.Equal(128, key.GetProperty("schema").GetProperty("maxLength").GetInt32());
    }

    private static JsonDocument ReadArtifact()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "docs", "openapi", "tenant-documents-v1.json");
            if (File.Exists(path))
                return JsonDocument.Parse(File.ReadAllText(path));
            directory = directory.Parent;
        }

        throw new FileNotFoundException("Tenant documents OpenAPI artifact not found.");
    }
}
