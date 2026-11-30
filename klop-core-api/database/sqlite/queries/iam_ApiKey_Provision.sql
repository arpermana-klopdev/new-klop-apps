INSERT INTO iam_ApiKeys (
    ApiKeyId,
    ServiceAccountId,
    KeyIdentifier,
    KeyHash,
    IsActive,
    CreatedAtUtc,
    ExpiresAtUtc,
    Description
)
VALUES (
    @ApiKeyId,
    @ServiceAccountId,
    @KeyIdentifier,
    @KeyHash,
    1,
    @CreatedAtUtc,
    @ExpiresAtUtc,
    @Description
);
