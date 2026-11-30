using System.Data.Common;
using System.Security.Cryptography;
using KLOP.Core.Application.Features.Identity;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;

namespace KLOP.Core.UnitTests;

public sealed class ApiKeyAuthenticatorTests
{
    [Fact]
    public async Task AuthenticatesActiveCredentialAndReturnsDatabasePermissions()
    {
        var fixture = CreateFixture();
        var account = await fixture.Authenticator.AuthenticateAsync(fixture.PresentedKey, default);

        Assert.NotNull(account);
        Assert.Equal(fixture.Credential.ServiceAccountId, account.Id);
        Assert.Equal(["system.info.read", "configuration.read"], account.Permissions);
    }

    [Theory]
    [InlineData("inactive")]
    [InlineData("expired")]
    [InlineData("revoked")]
    public async Task RejectsInactiveExpiredAndRevokedKeys(string state)
    {
        var fixture = CreateFixture();
        var credential = state switch
        {
            "inactive" => fixture.Credential with { IsActive = false },
            "expired" => fixture.Credential with { ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1) },
            "revoked" => fixture.Credential with { RevokedAtUtc = DateTimeOffset.UtcNow },
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
        var authenticator = new ApiKeyAuthenticator(new FakeIdentityRepository(credential, fixture.Permissions));

        Assert.Null(await authenticator.AuthenticateAsync(fixture.PresentedKey, default));
    }

    [Fact]
    public async Task RejectsMalformedAndIncorrectSecrets()
    {
        var fixture = CreateFixture();
        var wrongSecret = $"kcp_{fixture.Credential.KeyIdentifier}_{Encode(RandomNumberGenerator.GetBytes(32))}";

        Assert.Null(await fixture.Authenticator.AuthenticateAsync(string.Empty, default));
        Assert.Null(await fixture.Authenticator.AuthenticateAsync(wrongSecret, default));
    }

    [Fact]
    public async Task MissingPermissionMappingReturnsNoPermissions()
    {
        var fixture = CreateFixture();
        var authenticator = new ApiKeyAuthenticator(
            new FakeIdentityRepository(fixture.Credential, Array.Empty<string>()));

        var account = await authenticator.AuthenticateAsync(fixture.PresentedKey, default);

        Assert.NotNull(account);
        Assert.Empty(account.Permissions);
    }

    [Fact]
    public async Task CredentialStoreFailureIsNotConvertedToAuthenticationSuccess()
    {
        var fixture = CreateFixture();
        var repository = new FakeIdentityRepository(
            fixture.Credential,
            fixture.Permissions,
            new SimulatedDatabaseException());
        var authenticator = new ApiKeyAuthenticator(repository);

        await Assert.ThrowsAsync<SimulatedDatabaseException>(
            () => authenticator.AuthenticateAsync(fixture.PresentedKey, default));
    }

    private static Fixture CreateFixture()
    {
        var keyIdentifier = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
        var secret = RandomNumberGenerator.GetBytes(32);
        var credential = new ApiKeyCredential(
            keyIdentifier,
            SHA256.HashData(secret),
            Guid.Parse("68c4fe11-49aa-4ba2-9000-000000000001"),
            "KLOP_PLATFORM_APP",
            "KLOP NEXT Platform API",
            "APPLICATION",
            true,
            DateTimeOffset.UtcNow.AddDays(10),
            null);
        var key = $"kcp_{keyIdentifier}_{Encode(secret)}";
        CryptographicOperations.ZeroMemory(secret);
        return new Fixture(
            credential,
            key,
            ["system.info.read", "configuration.read"],
            new ApiKeyAuthenticator(new FakeIdentityRepository(
                credential,
                ["system.info.read", "configuration.read"])));
    }

    private static string Encode(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record Fixture(
        ApiKeyCredential Credential,
        string PresentedKey,
        IReadOnlyCollection<string> Permissions,
        ApiKeyAuthenticator Authenticator);

    private sealed class FakeIdentityRepository(
        ApiKeyCredential? credential,
        IReadOnlyCollection<string> permissions,
        Exception? failure = null) : IIdentityRepository
    {
        public Task<ApiKeyCredential?> GetApiKeyByIdentifierAsync(
            string keyIdentifier,
            CancellationToken cancellationToken)
        {
            if (failure is not null)
            {
                throw failure;
            }

            return Task.FromResult(
                credential?.KeyIdentifier == keyIdentifier ? credential : null);
        }

        public Task<IReadOnlyCollection<string>> GetEffectivePermissionsAsync(
            Guid serviceAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(permissions);
    }

    private sealed class SimulatedDatabaseException() : DbException;
}
