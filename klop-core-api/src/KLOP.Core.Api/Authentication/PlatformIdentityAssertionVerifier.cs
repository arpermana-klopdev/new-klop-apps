using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KLOP.Core.Api.Authentication;

public sealed class PlatformIdentityAssertionVerifier : IPlatformIdentityAssertionVerifier, IDisposable
{
    private const int MaximumAssertionLength = 8192;
    private readonly string? _issuer;
    private readonly string? _audience;
    private readonly RSA? _publicKey;

    public PlatformIdentityAssertionVerifier(IConfiguration configuration)
    {
        _issuer = configuration["KlopCore:PlatformIdentity:Issuer"];
        _audience = configuration["KlopCore:PlatformIdentity:Audience"];
        var publicKeyPem = configuration["KlopCore:PlatformIdentity:PublicKeyPem"];
        if (!string.IsNullOrWhiteSpace(publicKeyPem))
        {
            _publicKey = RSA.Create();
            _publicKey.ImportFromPem(publicKeyPem);
        }
    }

    public VerifiedPlatformIdentity? Verify(string? assertion, ClaimsPrincipal servicePrincipal)
    {
        if (_publicKey is null
            || string.IsNullOrWhiteSpace(_issuer)
            || string.IsNullOrWhiteSpace(_audience)
            || string.IsNullOrEmpty(assertion)
            || assertion.Length > MaximumAssertionLength)
        {
            return null;
        }

        var segments = assertion.Split('.');
        if (segments.Length != 3
            || !TryDecodeJson(segments[0], out var header)
            || !TryDecodeJson(segments[1], out var payload)
            || !TryDecodeBase64Url(segments[2], out var signature))
        {
            return null;
        }

        using (header)
        using (payload)
        {
            var now = DateTimeOffset.UtcNow;
            if (HasDuplicateProperties(header.RootElement)
                || HasDuplicateProperties(payload.RootElement)
                || !HasStringValue(header.RootElement, "alg", "RS256")
                || !HasStringValue(payload.RootElement, "iss", _issuer!)
                || !HasStringValue(payload.RootElement, "aud", _audience!)
                || !TryGetUnixTime(payload.RootElement, "exp", out var expiresAt)
                || expiresAt <= now
                || !IsOptionalNotBeforeValid(payload.RootElement, now))
            {
                return null;
            }

            var signingInput = Encoding.ASCII.GetBytes($"{segments[0]}.{segments[1]}");
            if (!_publicKey.VerifyData(
                    signingInput,
                    signature,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1))
            {
                return null;
            }

            var serviceAccountId = servicePrincipal.FindFirstValue("service_account_id");
            if (string.IsNullOrWhiteSpace(serviceAccountId)
                || !TryGetString(payload.RootElement, "service_account_id", out var assertedServiceAccountId)
                || !string.Equals(serviceAccountId, assertedServiceAccountId, StringComparison.Ordinal)
                || !TryGetString(payload.RootElement, "actor_reference", out var actorReference)
                || actorReference.Length > 128)
            {
                return null;
            }

            var scope = TryGetString(payload.RootElement, "scope", out var assertedScope)
                ? assertedScope
                : string.Empty;
            if (scope == "PLATFORM")
            {
                return new VerifiedPlatformIdentity(actorReference, null, scope);
            }

            if (scope != "TENANT"
                || !TryGetString(payload.RootElement, "tenant_reference", out var tenantReference)
                || tenantReference.Length > 128)
            {
                return null;
            }

            return new VerifiedPlatformIdentity(actorReference, tenantReference, scope);
        }
    }

    public void Dispose() => _publicKey?.Dispose();

    private static bool TryDecodeJson(string segment, out JsonDocument document)
    {
        document = null!;
        if (!TryDecodeBase64Url(segment, out var bytes))
        {
            return false;
        }

        try
        {
            var parsed = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });
            if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            {
                parsed.Dispose();
                return false;
            }

            document = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryDecodeBase64Url(string value, out byte[] bytes)
    {
        bytes = [];
        if (value.Length == 0 || value.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_')))
        {
            return false;
        }

        try
        {
            var base64 = value.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
            bytes = Convert.FromBase64String(base64);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool HasDuplicateProperties(JsonElement element)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryGetString(JsonElement element, string propertyName, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(value);
    }

    private static bool HasStringValue(JsonElement element, string propertyName, string expected) =>
        element.TryGetProperty(propertyName, out var property)
        && property.ValueKind == JsonValueKind.String
        && string.Equals(property.GetString(), expected, StringComparison.Ordinal);

    private static bool IsOptionalNotBeforeValid(JsonElement element, DateTimeOffset now)
    {
        if (!element.TryGetProperty("nbf", out _))
        {
            return true;
        }

        return TryGetUnixTime(element, "nbf", out var notBefore)
            && notBefore <= now.AddSeconds(30);
    }

    private static bool TryGetUnixTime(JsonElement element, string propertyName, out DateTimeOffset value)
    {
        value = default;
        if (!element.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.Number
            || !property.TryGetInt64(out var unixSeconds))
        {
            return false;
        }

        try
        {
            value = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
