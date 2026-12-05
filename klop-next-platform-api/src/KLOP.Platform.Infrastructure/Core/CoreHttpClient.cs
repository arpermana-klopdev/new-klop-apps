using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KLOP.Platform.Application.Core;
using Microsoft.Extensions.Configuration;

namespace KLOP.Platform.Infrastructure.Core;

public sealed class CoreHttpClient : ICoreClient, IDisposable
{
    public static readonly HttpRequestOptionsKey<bool> PrivateRequestMarker = new("KLOP.Platform.Core.PrivateRequest");

    private readonly HttpClient _httpClient;
    private readonly Uri _origin;
    private readonly string _apiKey;
    private readonly string _serviceAccountId;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly RSA _signingKey;
    private readonly object _signingLock = new();

    public CoreHttpClient(IConfiguration configuration)
        : this(configuration, new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
    }

    internal CoreHttpClient(IConfiguration configuration, HttpMessageHandler handler)
    {
        try
        {
            var section = configuration.GetSection("KlopCore:Client");
            _origin = ParseOrigin(section["Origin"]);
            var allowedOrigins = section.GetSection("AllowedOrigins").GetChildren()
                .Select(child => ParseOrigin(child.Value))
                .ToArray();
            if (allowedOrigins.Length == 0 || !allowedOrigins.Any(origin => SameOrigin(_origin, origin)))
            {
                throw new CoreClientConfigurationException();
            }

            _apiKey = Required(section["ApiKey"]);
            _issuer = Required(section["Issuer"]);
            _audience = Required(section["Audience"]);
            if (!Guid.TryParse(section["ServiceAccountId"], out var accountId) || accountId == Guid.Empty)
            {
                throw new CoreClientConfigurationException();
            }

            _serviceAccountId = accountId.ToString("D");
            var key = RSA.Create();
            try
            {
                var privateKeyPem = section["PrivateKeyPem"];
                if (string.IsNullOrWhiteSpace(privateKeyPem))
                {
                    throw new CoreClientConfigurationException();
                }
                key.ImportFromPem(privateKeyPem);
                if (key.KeySize < 2048 || key.ExportParameters(true).D is null)
                {
                    throw new CoreClientConfigurationException();
                }
            }
            catch
            {
                key.Dispose();
                throw;
            }

            _signingKey = key;
            _httpClient = new HttpClient(handler, disposeHandler: true);
        }
        catch (Exception exception) when (exception is not CoreClientConfigurationException)
        {
            handler.Dispose();
            throw new CoreClientConfigurationException();
        }
        catch
        {
            handler.Dispose();
            throw;
        }
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string pathAndQuery,
        CoreTenantIdentity identity,
        HttpContent? content = null,
        string? idempotencyKey = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage { Content = content, Method = method };
        request.RequestUri = GetRequestUri(pathAndQuery);
        request.Options.Set(PrivateRequestMarker, true);
        request.Headers.Add("X-API-Key", _apiKey);
        request.Headers.Add("X-Klop-Platform-Identity", Sign(identity));
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        if (correlationId is not null)
        {
            if (!Guid.TryParse(correlationId, out var correlation))
            {
                throw new ArgumentException("Correlation ID must be a GUID.", nameof(correlationId));
            }
            request.Headers.Add("X-Correlation-ID", correlation.ToString("D"));
        }

        return await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _signingKey.Dispose();
    }

    private string Sign(CoreTenantIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ValidateReference(identity.ActorReference);
        ValidateReference(identity.TenantReference);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = _issuer,
            aud = _audience,
            exp = now + 60,
            nbf = now,
            service_account_id = _serviceAccountId,
            actor_reference = identity.ActorReference,
            tenant_reference = identity.TenantReference,
            scope = "TENANT"
        }));
        var input = $"{header}.{payload}";
        byte[] signature;
        lock (_signingLock)
        {
            signature = _signingKey.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        return $"{input}.{Base64Url(signature)}";
    }

    private Uri GetRequestUri(string pathAndQuery)
    {
        if (string.IsNullOrEmpty(pathAndQuery)
            || !pathAndQuery.StartsWith("/api/v1/", StringComparison.Ordinal)
            || pathAndQuery.Contains('\\')
            || pathAndQuery.Contains('#')
            || pathAndQuery.Any(char.IsControl))
        {
            throw new ArgumentException("Invalid Core request path.", nameof(pathAndQuery));
        }

        var path = pathAndQuery.Split('?', 2)[0];
        foreach (var segment in path.Split('/'))
        {
            var decoded = Uri.UnescapeDataString(segment);
            if (decoded is "." or ".." || decoded.Contains('/') || decoded.Contains('\\') || decoded.Any(char.IsControl))
            {
                throw new ArgumentException("Invalid Core request path.", nameof(pathAndQuery));
            }
        }

        var uri = new Uri(_origin, pathAndQuery);
        if (!SameOrigin(_origin, uri) || !uri.AbsolutePath.StartsWith("/api/v1/", StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid Core request path.", nameof(pathAndQuery));
        }
        return uri;
    }

    private static Uri ParseOrigin(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var origin)
            || origin.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(origin.Host)
            || origin.UserInfo.Length != 0
            || origin.AbsolutePath != "/"
            || origin.Query.Length != 0
            || origin.Fragment.Length != 0)
        {
            throw new CoreClientConfigurationException();
        }
        return origin;
    }

    private static bool SameOrigin(Uri left, Uri right) =>
        string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(left.IdnHost, right.IdnHost, StringComparison.OrdinalIgnoreCase)
        && left.Port == right.Port;

    private static string Required(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl)
            ? value
            : throw new CoreClientConfigurationException();

    private static void ValidateReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 128 || reference.Any(char.IsControl))
        {
            throw new ArgumentException("Invalid Core identity.");
        }
    }

    private static string Base64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
