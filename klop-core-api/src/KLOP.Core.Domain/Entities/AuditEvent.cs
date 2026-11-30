namespace KLOP.Core.Domain.Entities;

public sealed record AuditEvent(
    Guid AuditEventId,
    DateTimeOffset OccurredAtUtc,
    Guid ActorServiceAccountId,
    string ActionCode,
    string EntityType,
    string? EntityIdentifier,
    string Outcome,
    string? CorrelationId,
    string? TenantReference,
    string? PlatformUserReference,
    string? MetadataJson);
