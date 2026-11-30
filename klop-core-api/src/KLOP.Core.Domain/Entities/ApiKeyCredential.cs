namespace KLOP.Core.Domain.Entities;

public sealed record ApiKeyCredential(
    string KeyIdentifier,
    byte[] KeyHash,
    Guid ServiceAccountId,
    string AccountCode,
    string DisplayName,
    string AccountTypeCode,
    bool IsActive,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc);
