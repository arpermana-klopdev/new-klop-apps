using System.Text.Json;
using KLOP.Platform.Api;
using KLOP.Platform.Api.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KLOP.Platform.UnitTests;

public sealed class TenantDocumentGeneratedOpenApiTests
{
    [Fact]
    public async Task GeneratedDocumentDescribesUploadsAndPdf()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthorization();
        builder.Services.AddControllers().AddApplicationPart(typeof(TenantDocumentsController).Assembly);
        Action<OpenApiOptions> configure = options =>
        {
            options.AddDocumentTransformer<BearerSecurityDocumentTransformer>();
            options.AddOperationTransformer<BearerSecurityOperationTransformer>();
        };
        var assembly = typeof(OpenApiOptions).Assembly;
        var addOpenApi = assembly.GetType("Microsoft.Extensions.DependencyInjection.OpenApiServiceCollectionExtensions")!
            .GetMethod("AddOpenApi", [typeof(IServiceCollection), typeof(Action<OpenApiOptions>)])!;
        addOpenApi.Invoke(null, [builder.Services, configure]);
        await using var app = builder.Build();
        app.MapControllers();
        var mapOpenApi = assembly.GetType("Microsoft.AspNetCore.Builder.OpenApiEndpointRouteBuilderExtensions")!
            .GetMethod("MapOpenApi", [typeof(IEndpointRouteBuilder), typeof(string)])!;
        mapOpenApi.Invoke(null, [app, "/openapi/{documentName}.json"]);
        await app.StartAsync();
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features
                .Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
            var paths = document.RootElement.GetProperty("paths");
            const string prefix = "/api/v1/tenants/{tenantId}";
            foreach (var route in new[] { "/documents/uploads", "/documents/{documentId}/versions" })
            {
                var operation = paths.GetProperty(prefix + route).GetProperty("post");
                var parameters = operation.GetProperty("parameters");
                var key = parameters.EnumerateArray().Single(p => p.GetProperty("name").GetString() == "Idempotency-Key");
                Assert.True(key.GetProperty("required").GetBoolean());
                var form = operation.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data");
                var schema = Resolve(document.RootElement, form.GetProperty("schema"));
                var properties = schema.GetProperty("properties");
                var file = properties.GetProperty(route.EndsWith("uploads", StringComparison.Ordinal) ? "Files" : "File");
                file = Resolve(document.RootElement, file);
                if (file.TryGetProperty("items", out var items)) file = Resolve(document.RootElement, items);
                Assert.Equal("binary", file.GetProperty("format").GetString());
                Assert.True(properties.TryGetProperty(route.EndsWith("uploads", StringComparison.Ordinal)
                    ? "DocumentTypeCodes" : "ExpectedCurrentVersion", out _));
                Assert.True(operation.GetProperty("security")[0].TryGetProperty("Bearer", out _));
            }
            var content = paths.GetProperty(prefix + "/documents/{documentId}/versions/{versionNumber}/content")
                .GetProperty("get").GetProperty("responses").GetProperty("200").GetProperty("content");
            var pdf = Resolve(document.RootElement, content.GetProperty("application/pdf").GetProperty("schema"));
            Assert.Equal("binary", pdf.GetProperty("format").GetString());
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private static JsonElement Resolve(JsonElement document, JsonElement schema)
    {
        if (!schema.TryGetProperty("$ref", out var reference)) return schema;
        var result = document;
        foreach (var segment in reference.GetString()!.Split('/').Skip(1))
            result = result.GetProperty(segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal));
        return result;
    }
}
