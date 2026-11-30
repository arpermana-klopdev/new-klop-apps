namespace KLOP.Core.Domain.Entities;

public sealed record SecurityEvent(
    Guid SecurityEventId,
    DateTimeOffset OccurredAtUtc,
    string EventCode,
    string Outcome,
    Guid? ServiceAccountId,
    string? KeyIdentifier,
    string? CorrelationId,
    string? RequestId);
