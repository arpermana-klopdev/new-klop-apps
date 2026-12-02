using KLOP.Core.Application.Features.Documents;

namespace KLOP.Core.Application.Interfaces;

public sealed record DocumentActorContext(
    string? TenantReference,
    string ActorReference,
    string ServiceAccountId,
    string? CorrelationId,
    string ScopeCode);

public interface IDocumentManagementRepository
{
    Task RecordRequestAuditAsync(
        DocumentActorContext actor,
        string actionCode,
        string outcome,
        int statusCode,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DocumentTypeRecord>> GetDocumentTypesAsync(CancellationToken cancellationToken);

    Task<DocumentGroupRecord> CreateGroupAsync(
        DocumentActorContext actor,
        string groupName,
        string? description,
        CancellationToken cancellationToken);

    Task<DocumentGroupRecord?> GetGroupAsync(
        string tenantReference,
        string groupId,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DocumentGroupRecord>> ListGroupsAsync(
        string tenantReference,
        CancellationToken cancellationToken);

    Task<DocumentGroupRecord?> UpdateGroupAsync(
        DocumentActorContext actor,
        string groupId,
        string groupName,
        string? description,
        int expectedRowVersion,
        CancellationToken cancellationToken);

    Task<bool> AddGroupMemberAsync(
        DocumentActorContext actor,
        string groupId,
        string documentId,
        CancellationToken cancellationToken);

    Task<bool> RemoveGroupMemberAsync(
        DocumentActorContext actor,
        string groupId,
        string documentId,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DocumentRecord>> ListDocumentsAsync(
        string tenantReference,
        string? groupId,
        CancellationToken cancellationToken);

    Task<DocumentRecord?> GetDocumentAsync(
        string tenantReference,
        string documentId,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DocumentVersionRecord>> GetDocumentVersionsAsync(
        string tenantReference,
        string documentId,
        CancellationToken cancellationToken);

    Task<DocumentVersionRecord?> GetDocumentVersionAsync(
        string tenantReference,
        string documentId,
        int versionNumber,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DocumentReviewDecisionRecord>> GetVersionReviewHistoryAsync(
        string tenantReference,
        string documentId,
        int versionNumber,
        CancellationToken cancellationToken);

    Task<DocumentUploadBatchResult> UploadBatchAsync(
        DocumentActorContext actor,
        string idempotencyKey,
        string requestFingerprint,
        string? groupId,
        IReadOnlyCollection<DocumentUploadInput> items,
        CancellationToken cancellationToken);

    Task<DocumentVersionRecord?> CreateDocumentVersionAsync(
        DocumentActorContext actor,
        string documentId,
        int expectedCurrentVersion,
        string idempotencyKey,
        string requestFingerprint,
        DocumentUploadInput input,
        CancellationToken cancellationToken);

    Task<DocumentVersionRecord?> ReviewVersionAsync(
        DocumentActorContext actor,
        string documentId,
        int versionNumber,
        string decisionCode,
        string? reason,
        string policyVersionId,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DocumentConfigurationVersion>> GetConfigurationHistoryAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        CancellationToken cancellationToken);

    Task<DocumentConfigurationVersion?> GetConfigurationVersionAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        int? versionNumber,
        CancellationToken cancellationToken);

    Task<DocumentConfigurationVersion?> SaveConfigurationDraftAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        string configurationJson,
        int? expectedDraftVersion,
        CancellationToken cancellationToken);

    Task<DocumentConfigurationVersion?> PublishConfigurationAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        int versionNumber,
        CancellationToken cancellationToken);

    Task<DocumentConfigurationVersion?> GetEffectiveConfigurationAsync(
        string tenantReference,
        string configTypeCode,
        string configKey,
        CancellationToken cancellationToken);
}
