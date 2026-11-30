namespace KLOP.Core.Domain.Entities;

public sealed record ApplicationLogEntry(
    Guid LogId,
    DateTimeOffset OccurredAtUtc,
    string LogLevelCode,
    string ApplicationName,
    string EnvironmentCode,
    string SourceContext,
    string EventCode,
    string MessageTemplate,
    string SanitizedPropertiesJson,
    string? CorrelationId,
    string? TraceId,
    string? RequestId,
    Guid? ServiceAccountId,
    string? TenantReference,
    string HttpMethod,
    string? RouteTemplate,
    int HttpStatusCode,
    double DurationMilliseconds,
    string? SanitizedException);
