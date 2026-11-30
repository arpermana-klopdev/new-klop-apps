using System.Security.Cryptography;
using KLOP.Core.Application.Abstractions.Security;
using KLOP.Core.Application.Interfaces;

namespace KLOP.Core.Application.Features.Identity;

public sealed class ApiKeyAuthenticator(IIdentityRepository identityRepository) : IApiKeyAuthenticator
{
    private const string KeyPrefix = "kcp";

    public async Task<AuthenticatedServiceAccount?> AuthenticateAsync(
        string presentedKey,
        CancellationToken cancellationToken)
    {
        if (!TryParse(presentedKey, out var keyIdentifier, out var secret))
        {
            return null;
        }

        try
        {
            var storedCredential = await identityRepository.GetApiKeyByIdentifierAsync(
                keyIdentifier,
                cancellationToken);

            if (storedCredential is null
                || !storedCredential.IsActive
                || storedCredential.RevokedAtUtc is not null
                || storedCredential.ExpiresAtUtc is { } expiresAtUtc && expiresAtUtc <= DateTimeOffset.UtcNow)
            {
                return null;
            }

            var presentedHash = SHA256.HashData(secret);
            if (storedCredential.KeyHash.Length != presentedHash.Length
                || !CryptographicOperations.FixedTimeEquals(storedCredential.KeyHash, presentedHash))
            {
                return null;
            }

            var permissions = await identityRepository.GetEffectivePermissionsAsync(
                storedCredential.ServiceAccountId,
                cancellationToken);

            return new AuthenticatedServiceAccount(
                storedCredential.ServiceAccountId,
                storedCredential.AccountCode,
                storedCredential.DisplayName,
                storedCredential.AccountTypeCode,
                permissions);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private static bool TryParse(
        string presentedKey,
        out string keyIdentifier,
        out byte[] secret)
    {
        keyIdentifier = string.Empty;
        secret = [];
        var parts = presentedKey.Split('_', 3);
        if (parts.Length != 3
            || !string.Equals(parts[0], KeyPrefix, StringComparison.Ordinal)
            || parts[1].Length != 32
            || !parts[1].All(Uri.IsHexDigit)
            || parts[2].Length != 43)
        {
            return false;
        }

        try
        {
            var base64 = parts[2].Replace('-', '+').Replace('_', '/') + "=";
            secret = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return false;
        }

        if (secret.Length != 32)
        {
            CryptographicOperations.ZeroMemory(secret);
            secret = [];
            return false;
        }

        keyIdentifier = parts[1].ToLowerInvariant();
        return true;
    }
}
