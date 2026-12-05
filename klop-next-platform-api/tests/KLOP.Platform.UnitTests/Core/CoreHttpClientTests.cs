using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KLOP.Platform.Application.Core;
using KLOP.Platform.Infrastructure.Core;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace KLOP.Platform.UnitTests.Core;

public sealed class CoreHttpClientTests
{
    private static readonly CoreTenantIdentity Identity = new("platform:user:42", "platform:tenant:7");
    private const string AccountId = "c57ca734-2094-4b79-a672-331794a58ab4";

    [Fact]
    public async Task SendsVerifiableTenantAssertionAndStreamsResponseWithoutRetry()
    {
        using var key = RSA.Create(2048);
        var handler = new CaptureHandler();
        using var client = new CoreHttpClient(Configuration(key), handler);
        using var response = await client.SendAsync(
            HttpMethod.Post, "/api/v1/documents/uploads", Identity,
            new StringContent("upload", Encoding.UTF8, "multipart/form-data"), "request-key", AccountId);

        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal(1, handler.Calls);
        Assert.Equal("https://core.example/api/v1/documents/uploads", handler.Uri);
        Assert.Equal("service-secret", handler.ApiKey);
        Assert.Equal("request-key", handler.IdempotencyKey);
        Assert.Equal(AccountId, handler.CorrelationId);
        Assert.True(handler.Private);
        Assert.NotNull(handler.Assertion);
        var segments = handler.Assertion!.Split('.');
        Assert.Equal(3, segments.Length);
        Assert.True(key.VerifyData(Encoding.ASCII.GetBytes($"{segments[0]}.{segments[1]}"),
            Decode(segments[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var header = JsonDocument.Parse(Decode(segments[0]));
        using var payload = JsonDocument.Parse(Decode(segments[1]));
        Assert.Equal("RS256", header.RootElement.GetProperty("alg").GetString());
        Assert.Equal("platform", payload.RootElement.GetProperty("iss").GetString());
        Assert.Equal("core", payload.RootElement.GetProperty("aud").GetString());
        Assert.Equal(AccountId, payload.RootElement.GetProperty("service_account_id").GetString());
        Assert.Equal("TENANT", payload.RootElement.GetProperty("scope").GetString());
        Assert.Equal(Identity.ActorReference, payload.RootElement.GetProperty("actor_reference").GetString());
        Assert.Equal(Identity.TenantReference, payload.RootElement.GetProperty("tenant_reference").GetString());
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.InRange(payload.RootElement.GetProperty("exp").GetInt64(), now + 55, now + 60);
        Assert.InRange(payload.RootElement.GetProperty("nbf").GetInt64(), now - 5, now);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("response", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void ProductionHandlerDoesNotFollowRedirectsOrUseCookies()
    {
        using var handler = CoreHttpClient.CreateHandler();
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
    }

    [Theory]
    [InlineData("Origin", "http://core.example")]
    [InlineData("Origin", "https://evil.example")]
    [InlineData("Origin", "https://core.example/path")]
    [InlineData("Origin", "https://user@core.example")]
    [InlineData("AllowedOrigins:0", "http://core.example")]
    [InlineData("ApiKey", "")]
    [InlineData("ServiceAccountId", "not-a-guid")]
    [InlineData("Issuer", "")]
    [InlineData("Audience", "")]
    [InlineData("PrivateKeyPem", "bad")]
    public void InvalidConfigurationFailsClosedWithoutExposingSecrets(string keyName, string value)
    {
        using var key = RSA.Create(2048);
        var configuration = Configuration(key, keyName, value);
        var exception = Assert.Throws<CoreClientConfigurationException>(() =>
            new CoreHttpClient(configuration, new CaptureHandler()));
        Assert.DoesNotContain("service-secret", exception.ToString());
    }

    [Fact]
    public void RejectsWeakSigningKey()
    {
        using var key = RSA.Create(1024);
        Assert.Throws<CoreClientConfigurationException>(() =>
            new CoreHttpClient(Configuration(key), new CaptureHandler()));
    }

    [Fact]
    public void RejectsPublicKeyAsSigningKey()
    {
        using var key = RSA.Create(2048);
        Assert.Throws<CoreClientConfigurationException>(() =>
            new CoreHttpClient(Configuration(key, "PrivateKeyPem", key.ExportSubjectPublicKeyInfoPem()), new CaptureHandler()));
    }

    [Fact]
    public async Task DeferredClientActivatesWithoutConfigurationAndFailsOnSend()
    {
        using var client = new DeferredCoreClient(new ConfigurationBuilder().Build());
        var content = new TrackingContent();
        await Assert.ThrowsAsync<CoreClientConfigurationException>(() =>
            client.SendAsync(HttpMethod.Post, "/api/v1/documents/uploads", Identity, content));
        Assert.True(content.Disposed);
    }

    [Theory]
    [InlineData("GET", "https://evil.example/api/v1/documents")]
    [InlineData("GET", "//evil.example/api/v1/documents")]
    [InlineData("GET", "/api/v1/documents/%2e%2e/service-accounts")]
    [InlineData("GET", "/api/v1/documents/x%2fy")]
    [InlineData("GET", "/api/v1/service-accounts/me")]
    [InlineData("POST", "/api/v1/document-types")]
    [InlineData("GET", "/api/v1/documents?url=https://evil.example")]
    [InlineData("GET", "/api/v1/documents?groupId=x&other=y")]
    [InlineData("GET", "/api/v1/document-configurations/TENANT/UPLOAD_POLICY/default")]
    [InlineData("POST", "/api/v1/document-configurations/effective/UPLOAD_POLICY/default")]
    [InlineData("GET", "/api/v1/document-configurations/effective/SECRET/default")]
    public async Task RejectsUnapprovedRequestsBeforeSending(string method, string path)
    {
        using var key = RSA.Create(2048);
        var handler = new CaptureHandler();
        using var client = new CoreHttpClient(Configuration(key), handler);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.SendAsync(new HttpMethod(method), path, Identity));
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("GET", "/api/v1/document-types")]
    [InlineData("POST", "/api/v1/document-groups")]
    [InlineData("PUT", "/api/v1/document-groups/group-1/documents/doc-1")]
    [InlineData("GET", "/api/v1/documents?groupId=group-1")]
    [InlineData("GET", "/api/v1/documents/doc-1/versions/1/content")]
    [InlineData("POST", "/api/v1/documents/doc-1/versions/1/review")]
    [InlineData("GET", "/api/v1/document-configurations/effective/UPLOAD_POLICY/default")]
    [InlineData("GET", "/api/v1/document-configurations/effective/REVIEW_POLICY/default")]
    public async Task AllowsDocumentContractRoutes(string method, string path)
    {
        using var key = RSA.Create(2048);
        var handler = new CaptureHandler();
        using var client = new CoreHttpClient(Configuration(key), handler);
        using var response = await client.SendAsync(new HttpMethod(method), path, Identity);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task RejectsInvalidIdentityAndDisposesTransferredContent()
    {
        using var key = RSA.Create(2048);
        var handler = new CaptureHandler();
        using var client = new CoreHttpClient(Configuration(key), handler);
        var content = new TrackingContent();
        await Assert.ThrowsAsync<ArgumentException>(() => client.SendAsync(
            HttpMethod.Post, "/api/v1/documents/uploads", new CoreTenantIdentity("", "tenant"), content));
        Assert.True(content.Disposed);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ReturnsHeadersWithoutBufferingResponseBody()
    {
        using var key = RSA.Create(2048);
        using var client = new CoreHttpClient(Configuration(key), new StreamingHandler());
        using var response = await client.SendAsync(HttpMethod.Get, "/api/v1/documents/doc/versions/1/content", Identity);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task DoesNotRetryFailedRequests()
    {
        using var key = RSA.Create(2048);
        var handler = new FailingHandler();
        using var client = new CoreHttpClient(Configuration(key), handler);
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.SendAsync(HttpMethod.Post, "/api/v1/documents/uploads", Identity));
        Assert.Equal(1, handler.Calls);
    }

    private static IConfiguration Configuration(RSA key, string? overrideKey = null, string? value = null)
    {
        var data = new Dictionary<string, string?>
        {
            ["KlopCore:Client:Origin"] = "https://core.example",
            ["KlopCore:Client:AllowedOrigins:0"] = "https://core.example",
            ["KlopCore:Client:ApiKey"] = "service-secret",
            ["KlopCore:Client:ServiceAccountId"] = AccountId,
            ["KlopCore:Client:Issuer"] = "platform",
            ["KlopCore:Client:Audience"] = "core",
            ["KlopCore:Client:PrivateKeyPem"] = key.ExportPkcs8PrivateKeyPem()
        };
        if (overrideKey is not null) data[$"KlopCore:Client:{overrideKey}"] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(data).Build();
    }

    private static byte[] Decode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? Uri { get; private set; }
        public string? ApiKey { get; private set; }
        public string? Assertion { get; private set; }
        public string? IdempotencyKey { get; private set; }
        public string? CorrelationId { get; private set; }
        public bool Private { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Uri = request.RequestUri!.ToString();
            ApiKey = request.Headers.GetValues("X-API-Key").Single();
            Assertion = request.Headers.GetValues("X-Klop-Platform-Identity").Single();
            IdempotencyKey = request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.Single() : null;
            CorrelationId = request.Headers.TryGetValues("X-Correlation-ID", out var ids) ? ids.Single() : null;
            Private = request.Options.TryGetValue(CoreHttpClient.PrivateRequestMarker, out var marked) && marked;
            var content = new StringContent("response");
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TemporaryRedirect) { Content = content });
        }
    }

    private sealed class TrackingContent : StringContent
    {
        public bool Disposed { get; private set; }
        public TrackingContent() : base("content") { }
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class StreamingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new NonBufferableContent() });
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new HttpRequestException("Connection failed.");
        }
    }

    private sealed class NonBufferableContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new InvalidOperationException("Response was buffered.");

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
