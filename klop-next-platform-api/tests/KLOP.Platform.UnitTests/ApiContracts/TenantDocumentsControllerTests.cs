using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Encodings.Web;
using KLOP.Platform.Api.Controllers;
using KLOP.Platform.Application;
using KLOP.Platform.Application.Core;
using KLOP.Platform.Domain;
using KLOP.Platform.Infrastructure.Core;
using KLOP.Core.Api.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace KLOP.Platform.UnitTests;

public sealed class TenantDocumentsControllerTests
{
    [Fact]
    public async Task ReadProjectsKnownFieldsAndDoesNotForwardUnknownStorageReference()
    {
        var client = new FakeCoreClient
        {
            Response = """[{"documentId":"abc","documentTypeCode":"INVOICE","sha256":"abc","contentLength":5,"currentVersionNumber":1,"currentReviewStatus":"PENDING","versionCount":1,"sanitizedFileName":"test.pdf","createdAtUtc":"2026-01-01T00:00:00Z","privateObjectReference":"secret"}]"""
        };
        var controller = Create(client);
        var result = await controller.Documents(7, null, CancellationToken.None);
        Assert.IsType<EmptyResult>(result);
        var body = Encoding.UTF8.GetString(((MemoryStream)controller.Response.Body).ToArray());
        Assert.DoesNotContain("privateObjectReference", body);
        Assert.DoesNotContain("secret", body);
        Assert.Equal("/api/v1/documents", client.Paths.Single());
        Assert.Equal(new CoreTenantIdentity("platform:installation-1:user:41", "platform:installation-1:tenant:7"), client.Identities.Single());
        Assert.Equal("private, no-store", controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task DocumentTypeCatalogExcludesInactiveTypes()
    {
        var client = new FakeCoreClient
        {
            Response = """[{"code":"INVOICE","displayName":"Invoice","isActive":true},{"code":"OLD","displayName":"Old","isActive":false}]"""
        };
        var controller = Create(client);
        Assert.IsType<EmptyResult>(await controller.Types(7, CancellationToken.None));
        var body = Encoding.UTF8.GetString(((MemoryStream)controller.Response.Body).ToArray());
        Assert.Contains("INVOICE", body);
        Assert.DoesNotContain("OLD", body);
    }

    [Fact]
    public async Task NoMappingApprovalDoesNotCallCore()
    {
        var client = new FakeCoreClient();
        var controller = Create(client, approved: false);
        var result = Assert.IsType<ObjectResult>(await controller.Types(7, CancellationToken.None));
        Assert.Equal(403, result.StatusCode);
        Assert.Empty(client.Paths);
    }

    [Theory]
    [InlineData("?search=invoice")]
    [InlineData("?page=1")]
    [InlineData("?groupId=a&groupId=b")]
    public async Task UnsupportedListQueryIsRejected(string query)
    {
        var client = new FakeCoreClient();
        var controller = Create(client);
        controller.Request.QueryString = new QueryString(query);
        var result = Assert.IsType<ObjectResult>(await controller.Documents(7, null, CancellationToken.None));
        Assert.Equal(400, result.StatusCode);
        Assert.Empty(client.Paths);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task NonPositiveVersionIsRejectedBeforeCore(int version)
    {
        var client = new FakeCoreClient();
        var controller = Create(client);
        var result = Assert.IsType<ObjectResult>(await controller.Content(7, "abc", version, CancellationToken.None));
        Assert.Equal(400, result.StatusCode);
        Assert.Empty(client.Paths);
    }

    [Fact]
    public async Task UpstreamAuthenticationFailureIsNotReportedAsUserAuthenticationFailure()
    {
        var client = new FakeCoreClient { Status = HttpStatusCode.Unauthorized, Response = "private upstream detail" };
        var controller = Create(client);
        var result = Assert.IsType<ObjectResult>(await controller.Types(7, CancellationToken.None));
        Assert.Equal(503, result.StatusCode);
        Assert.DoesNotContain("private upstream detail", ((ProblemDetails)result.Value!).Detail);
    }

    [Fact]
    public async Task UploadUsesPublishedPolicyAndPreservesInvalidFilesForCoreItemOutcomes()
    {
        var client = new FakeCoreClient
        {
            Response = """{"uploadBatchId":"batch","statusCode":"COMPLETE","isReplay":false,"items":[]}"""
        };
        var controller = Create(client);
        const string boundary = "test-boundary";
        var body = "--test-boundary\r\nContent-Disposition: form-data; name=\"documentTypeCodes\"\r\n\r\nINVOICE\r\n" +
                   "--test-boundary\r\nContent-Disposition: form-data; name=\"files\"; filename=\"invalid.txt\"\r\nContent-Type: text/plain\r\n\r\nnot a pdf\r\n" +
                   "--test-boundary--\r\n";
        controller.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        controller.Request.ContentType = $"multipart/form-data; boundary={boundary}";
        controller.Request.ContentLength = controller.Request.Body.Length;
        controller.Request.Headers["Idempotency-Key"] = "test-key";
        var result = await controller.Upload(7, new GatewayBatchForm(), "test-key", CancellationToken.None);
        Assert.IsType<EmptyResult>(result);
        Assert.Equal(2, client.Paths.Count);
        Assert.Contains("not a pdf", client.UploadBody);
        Assert.Contains("text/plain", client.UploadBody);
        Assert.Equal("test-key", client.IdempotencyKey);
    }

    [Fact]
    public async Task RealClientSignsValidatedTenantAndDoesNotSendForDeniedRequest()
    {
        using var key = RSA.Create(2048);
        var serviceAccount = Guid.NewGuid().ToString("D");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["KlopCore:Client:Origin"] = "https://core.example",
            ["KlopCore:Client:AllowedOrigins:0"] = "https://core.example",
            ["KlopCore:Client:ApiKey"] = "test-api-key",
            ["KlopCore:Client:ServiceAccountId"] = serviceAccount,
            ["KlopCore:Client:Issuer"] = "platform",
            ["KlopCore:Client:Audience"] = "core",
            ["KlopCore:Client:PrivateKeyPem"] = key.ExportPkcs8PrivateKeyPem()
        }).Build();
        var handler = new CaptureHandler();
        using var client = new CoreHttpClient(configuration, handler);
        var controller = Create(client);
        Assert.IsType<EmptyResult>(await controller.Types(7, CancellationToken.None));
        Assert.Equal(1, handler.Count);
        Assert.Equal("test-api-key", handler.ApiKey);
        Assert.Equal("platform:installation-1:user:41", handler.Actor);
        Assert.Equal("platform:installation-1:tenant:7", handler.Tenant);
        using var verifier = CreateVerifier(key, "platform", "core");
        var principal = ServicePrincipal(serviceAccount);
        Assert.Equal(new VerifiedPlatformIdentity("platform:installation-1:user:41", "platform:installation-1:tenant:7", "TENANT"),
            verifier.Verify(handler.Assertion, principal));
        using var wrongIssuer = CreateVerifier(key, "wrong", "core");
        using var wrongAudience = CreateVerifier(key, "platform", "wrong");
        Assert.Null(wrongIssuer.Verify(handler.Assertion, principal));
        Assert.Null(wrongAudience.Verify(handler.Assertion, principal));
        Assert.Null(verifier.Verify(handler.Assertion, ServicePrincipal(Guid.NewGuid().ToString("D"))));
        Assert.Null(verifier.Verify(ExpireAssertion(handler.Assertion!, key), principal));
        var denied = Create(client, approved: false);
        Assert.Equal(403, Assert.IsType<ObjectResult>(await denied.Types(7, CancellationToken.None)).StatusCode);
        Assert.Equal(1, handler.Count);
    }

    private static PlatformIdentityAssertionVerifier CreateVerifier(RSA key, string issuer, string audience) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["KlopCore:PlatformIdentity:Issuer"] = issuer,
            ["KlopCore:PlatformIdentity:Audience"] = audience,
            ["KlopCore:PlatformIdentity:PublicKeyPem"] = key.ExportSubjectPublicKeyInfoPem()
        }).Build());

    private static ClaimsPrincipal ServicePrincipal(string account) =>
        new(new ClaimsIdentity([new Claim("service_account_id", account)], "test"));

    private static string ExpireAssertion(string assertion, RSA key)
    {
        var parts = assertion.Split('.');
        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
        var json = JsonNode.Parse(Convert.FromBase64String(payload))!;
        json["exp"] = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();
        static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var input = $"{parts[0]}.{Encode(JsonSerializer.SerializeToUtf8Bytes(json))}";
        return $"{input}.{Encode(key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))}";
    }

    [Fact]
    public async Task MvcPipelineDoesNotConsumeMultipartBeforeAuthorizationAndForwarding()
    {
        var client = new FakeCoreClient
        {
            Response = """{"uploadBatchId":"batch","statusCode":"COMPLETE","isReplay":false,"items":[]}"""
        };
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(DispatchProxy.Create<IPlatformRepository, RepositoryProxy>());
        builder.Services.AddSingleton(new DocumentGatewayAuthorizationOptions
            { MappingApproved = true, DeploymentNamespace = "installation-1" });
        builder.Services.AddScoped<DocumentGatewayAuthorizationService>();
        builder.Services.AddSingleton<ICoreClient>(client);
        builder.Services.AddControllers().AddApplicationPart(typeof(TenantDocumentsController).Assembly);
        await using var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var http = new HttpClient { BaseAddress = new Uri(address) };
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("INVOICE"), "documentTypeCodes");
        form.Add(new StringContent("invalid file"), "files", "file.txt");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tenants/7/documents/uploads") { Content = form };
        request.Headers.Add("Idempotency-Key", "pipeline-test");
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("invalid file", client.UploadBody);
        Assert.Equal("pipeline-test", client.IdempotencyKey);
        foreach (var header in new[] { "X-Klop-Platform-Identity", "X-Actor-Reference", "X-Tenant-Reference", "X-Klop-Tenant-Id", "X-API-Key" })
        {
            using var rejectedRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/tenants/7/document-types");
            rejectedRequest.Headers.Add(header, "attacker-value");
            using var rejected = await http.SendAsync(rejectedRequest);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.Equal(2, client.Paths.Count);
            Assert.DoesNotContain("attacker-value", await rejected.Content.ReadAsStringAsync());
        }
    }

    public sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", "41"), new Claim("sid", Guid.NewGuid().ToString("D"))
            ], Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }

    private static TenantDocumentsController Create(ICoreClient client, bool approved = true)
    {
        var repository = DispatchProxy.Create<IPlatformRepository, RepositoryProxy>();
        var auth = new DocumentGatewayAuthorizationService(repository,
            new DocumentGatewayAuthorizationOptions { MappingApproved = approved, DeploymentNamespace = "installation-1" });
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", "41"),
                new Claim("sid", Guid.NewGuid().ToString("D"))
            ], "Bearer"))
        };
        context.Response.Body = new MemoryStream();
        return new TenantDocumentsController(auth, client) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    public class RepositoryProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name switch
            {
                nameof(IPlatformRepository.ValidateSession) => Task.CompletedTask,
                nameof(IPlatformRepository.MyTenants) => Task.FromResult<IReadOnlyList<TenantSummary>>(
                    [new TenantSummary { TenantId = 7, TenantStatusCode = "ACTIVE", MembershipStatusCode = "ACTIVE" }]),
                _ => throw new NotSupportedException()
            };
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public int Count { get; private set; }
        public string? ApiKey { get; private set; }
        public string? Actor { get; private set; }
        public string? Tenant { get; private set; }
        public string? Assertion { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            ApiKey = request.Headers.GetValues("X-API-Key").Single();
            Assertion = request.Headers.GetValues("X-Klop-Platform-Identity").Single();
            var payload = Assertion.Split('.')[1]
                .Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
            using var claims = JsonDocument.Parse(Convert.FromBase64String(payload));
            Actor = claims.RootElement.GetProperty("actor_reference").GetString();
            Tenant = claims.RootElement.GetProperty("tenant_reference").GetString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("[]", Encoding.UTF8, "application/json") });
        }
    }

    private sealed class FakeCoreClient : ICoreClient
    {
        public List<string> Paths { get; } = [];
        public List<CoreTenantIdentity> Identities { get; } = [];
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public string Response { get; init; } = "[]";
        public string? UploadBody { get; private set; }
        public string? IdempotencyKey { get; private set; }

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string pathAndQuery,
            CoreTenantIdentity identity, HttpContent? content = null, string? idempotencyKey = null,
            string? correlationId = null, CancellationToken cancellationToken = default)
        {
            Paths.Add(pathAndQuery);
            Identities.Add(identity);
            if (content is not null)
            {
                UploadBody = await content.ReadAsStringAsync(cancellationToken);
                content.Dispose();
                IdempotencyKey = idempotencyKey;
            }
            if (pathAndQuery.Contains("document-configurations", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"statusCode":"PUBLISHED","configurationJson":"{\"maxFiles\":2,\"maxFileBytes\":20,\"maxBatchBytes\":20,\"allowedContentTypes\":[\"application/pdf\"]}"}""",
                        Encoding.UTF8, "application/json")
                };
            return new HttpResponseMessage(Status) { Content = new StringContent(Response, Encoding.UTF8, "application/json") };
        }
    }
}
