INSERT INTO log_SecurityEvents (
    SecurityEventId,
    OccurredAtUtc,
    EventCode,
    Outcome,
    ServiceAccountId,
    KeyIdentifier,
    CorrelationId,
    RequestId
)
VALUES (
    @SecurityEventId,
    @OccurredAtUtc,
    @EventCode,
    @Outcome,
    @ServiceAccountId,
    @KeyIdentifier,
    @CorrelationId,
    @RequestId
);
