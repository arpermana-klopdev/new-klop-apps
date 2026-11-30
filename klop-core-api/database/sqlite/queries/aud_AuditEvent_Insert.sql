INSERT INTO aud_AuditEvents (
    AuditEventId,
    OccurredAtUtc,
    ActorServiceAccountId,
    PlatformUserReference,
    TenantReference,
    ActionCode,
    EntityType,
    EntityIdentifier,
    MetadataJson,
    CorrelationId,
    Outcome
)
VALUES (
    @AuditEventId,
    @OccurredAtUtc,
    @ActorServiceAccountId,
    @PlatformUserReference,
    @TenantReference,
    @ActionCode,
    @EntityType,
    @EntityIdentifier,
    @MetadataJson,
    @CorrelationId,
    @Outcome
);
