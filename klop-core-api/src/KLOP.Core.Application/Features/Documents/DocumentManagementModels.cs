namespace KLOP.Core.Application.Features.Documents;

public sealed record DocumentTypeRecord(string Code, string DisplayName, bool IsActive);

public sealed record DocumentGroupRecord(
    string GroupId,
    string GroupName,
    string? Description,
    int DocumentCount,
    int RowVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record DocumentRecord(
    string DocumentId,
    string DocumentTypeCode,
    string Sha256,
    long ContentLength,
    int CurrentVersionNumber,
    string CurrentReviewStatus,
    int VersionCount,
    string SanitizedFileName,
    DateTimeOffset CreatedAtUtc);

public sealed record DocumentVersionRecord(
    string DocumentId,
    string DocumentVersionId,
    int VersionNumber,
    string? PredecessorVersionId,
    string Sha256,
    long ContentLength,
    string SanitizedFileName,
    string PrivateObjectReference,
    string ReviewStatus,
    DateTimeOffset CreatedAtUtc);

public sealed record DocumentReviewDecisionRecord(
    string ReviewDecisionId,
    string DocumentId,
    string DocumentVersionId,
    string DecisionCode,
    string ActorReference,
    string? Reason,
    string PolicyVersionId,
    DateTimeOffset OccurredAtUtc);

public sealed record DocumentUploadInput(
    int ItemNumber,
    string DocumentTypeCode,
    string SanitizedFileName,
    string? Sha256,
    long ContentLength,
    string? ContentType,
    Stream? Content,
    string? ValidationErrorCode);

public sealed record DocumentUploadItemResult(
    int ItemNumber,
    string StatusCode,
    string? ResultCode,
    string? DocumentId,
    int? VersionNumber);

public sealed record DocumentUploadBatchResult(
    string UploadBatchId,
    string StatusCode,
    bool IsReplay,
    IReadOnlyCollection<DocumentUploadItemResult> Items);

public sealed record DocumentConfigurationVersion(
    string ConfigVersionId,
    string ScopeCode,
    string? TenantReference,
    string ConfigTypeCode,
    string ConfigKey,
    int VersionNumber,
    string StatusCode,
    string ConfigurationJson,
    DateTimeOffset CreatedAtUtc,
    string CreatedByActorReference,
    DateTimeOffset? PublishedAtUtc,
    string? PublishedByActorReference);

public sealed record DocumentConfigurationDraft(
    string ConfigTypeCode,
    string ConfigKey,
    string ConfigurationJson);

public sealed record DocumentConfigurationValidation(
    bool IsValid,
    IReadOnlyCollection<string> Errors);
