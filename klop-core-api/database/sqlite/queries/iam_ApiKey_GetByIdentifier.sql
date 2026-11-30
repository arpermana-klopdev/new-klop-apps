SELECT
    k.KeyIdentifier,
    k.KeyHash,
    a.ServiceAccountId,
    a.AccountCode,
    a.DisplayName,
    a.ServiceAccountTypeCode AS AccountTypeCode,
    k.IsActive,
    k.ExpiresAtUtc,
    k.RevokedAtUtc
FROM iam_ApiKeys AS k
INNER JOIN iam_ServiceAccounts AS a ON a.ServiceAccountId = k.ServiceAccountId
WHERE k.KeyIdentifier = @KeyIdentifier
  AND a.StatusCode = 'Active';
