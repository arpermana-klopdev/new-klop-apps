using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using KLOP.Core.Api.Authentication;
using Microsoft.Extensions.Configuration;

namespace KLOP.Core.UnitTests;

public sealed class PlatformIdentityAssertionVerifierTests
{
    [Fact]
    public void VerifyAcceptsValidPlatformSignedTenantAssertion()
    {
        using var key = RSA.Create(2048);
        var serviceAccountId = Guid.NewGuid().ToString("D");
        using var verifier = CreateVerifier(key);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("service_account_id", serviceAccountId)],
            "test"));
        var token = CreateToken(key, """{"alg":"RS256"}""", Payload(serviceAccountId));

        var verified = verifier.Verify(token, principal);

        Assert.Equal(new VerifiedPlatformIdentity("actor-1", "tenant-1", "TENANT"), verified);
    }

    [Fact]
    public void VerifyRejectsMalformedSignedClaimValuesWithoutThrowing()
    {
        using var key = RSA.Create(2048);
        var serviceAccountId = Guid.NewGuid().ToString("D");
        using var verifier = CreateVerifier(key);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("service_account_id", serviceAccountId)],
            "test"));
        var validPayload = Payload(serviceAccountId);
        var malformed = new[]
        {
            ("""{"alg":5}""", validPayload),
            ("""{"alg":"RS256"}""", Payload(serviceAccountId, expiry: "9223372036854775807")),
            ("""{"alg":"RS256"}""", Payload(serviceAccountId, notBefore: "\"now\""))
        };

        foreach (var (header, payload) in malformed)
        {
            Assert.Null(verifier.Verify(CreateToken(key, header, payload), principal));
        }
    }

    private static PlatformIdentityAssertionVerifier CreateVerifier(RSA key) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["KlopCore:PlatformIdentity:Issuer"] = "https://platform.example",
            ["KlopCore:PlatformIdentity:Audience"] = "klop-core",
            ["KlopCore:PlatformIdentity:PublicKeyPem"] = key.ExportSubjectPublicKeyInfoPem()
        }).Build());

    private static string Payload(
        string serviceAccountId,
        string? expiry = null,
        string? notBefore = null) =>
        $$"""{"iss":"https://platform.example","aud":"klop-core","exp":{{expiry ?? DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds().ToString()}},"nbf":{{notBefore ?? DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds().ToString()}},"service_account_id":"{{serviceAccountId}}","actor_reference":"actor-1","scope":"TENANT","tenant_reference":"tenant-1"}""";

    private static string CreateToken(RSA key, string header, string payload)
    {
        var encodedHeader = Encode(Encoding.UTF8.GetBytes(header));
        var encodedPayload = Encode(Encoding.UTF8.GetBytes(payload));
        var signingInput = $"{encodedHeader}.{encodedPayload}";
        var signature = key.SignData(
            Encoding.ASCII.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        return $"{signingInput}.{Encode(signature)}";
    }

    private static string Encode(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
