using System.Data;
using System.Data.Common;
using System.Text.Json;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Abstractions.Storage;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Infrastructure.Configuration;
using Microsoft.Data.Sqlite;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed partial class DocumentManagementRepository(
    IDatabaseConnectionFactory connectionFactory,
    IUnitOfWork unitOfWork,
    IObjectStorage objectStorage,
    DatabaseProviderOptions providerOptions) : IDocumentManagementRepository
{
    public async Task RecordRequestAuditAsync(
        DocumentActorContext actor,
        string actionCode,
        string outcome,
        int statusCode,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await WriteAuditAsync(
            transaction,
            actor,
            actionCode,
            "DocumentApiRequest",
            null,
            outcome,
            $"http-{statusCode}",
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<DocumentTypeRecord>> GetDocumentTypesAsync(
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var rows = await connection.QueryAsync<DocumentTypeRow>(new CommandDefinition(
            "SELECT DocumentTypeCode AS Code, DisplayName, IsActive FROM mst_DocumentTypes ORDER BY DocumentTypeCode",
            cancellationToken: cancellationToken));
        return rows.Select(row => new DocumentTypeRecord(row.Code, row.DisplayName, row.IsActive != 0)).ToArray();
    }

    public async Task<DocumentGroupRecord> CreateGroupAsync(
        DocumentActorContext actor,
        string groupName,
        string? description,
        CancellationToken cancellationToken)
    {
        EnsureTenant(actor);
        EnsureSqlite();
        var groupId = Guid.NewGuid().ToString("N");
        var now = UtcNow();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO doc_DocumentGroups
                (DocumentGroupId, TenantReference, GroupName, Description,
                 CreatedByActorReference, CreatedAtUtc)
            VALUES
                (@GroupId, @TenantReference, @GroupName, @Description,
                 @ActorReference, @Now)
            """,
            new
            {
                GroupId = groupId,
                actor.TenantReference,
                GroupName = groupName.Trim(),
                Description = NullIfWhiteSpace(description),
                actor.ActorReference,
                Now = now
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            "document.group.created",
            "DocumentGroup",
            groupId,
            "success",
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (await GetGroupAsync(actor.TenantReference!, groupId, cancellationToken))!;
    }

    public async Task<DocumentGroupRecord?> GetGroupAsync(
        string tenantReference,
        string groupId,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<DocumentGroupRow>(new CommandDefinition(
            GroupSelect + " WHERE g.TenantReference = @TenantReference AND g.DocumentGroupId = @GroupId",
            new { TenantReference = tenantReference, GroupId = groupId },
            cancellationToken: cancellationToken));
        return row is null ? null : ToGroup(row);
    }

    public async Task<IReadOnlyCollection<DocumentGroupRecord>> ListGroupsAsync(
        string tenantReference,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var rows = await connection.QueryAsync<DocumentGroupRow>(new CommandDefinition(
            GroupSelect + " WHERE g.TenantReference = @TenantReference ORDER BY g.CreatedAtUtc DESC",
            new { TenantReference = tenantReference },
            cancellationToken: cancellationToken));
        return rows.Select(ToGroup).ToArray();
    }

    public async Task<DocumentGroupRecord?> UpdateGroupAsync(
        DocumentActorContext actor,
        string groupId,
        string groupName,
        string? description,
        int expectedRowVersion,
        CancellationToken cancellationToken)
    {
        EnsureTenant(actor);
        EnsureSqlite();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var changed = await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE doc_DocumentGroups
            SET GroupName = @GroupName,
                Description = @Description,
                UpdatedAtUtc = @Now,
                RowVersion = RowVersion + 1
            WHERE TenantReference = @TenantReference
              AND DocumentGroupId = @GroupId
              AND RowVersion = @ExpectedRowVersion
            """,
            new
            {
                GroupName = groupName.Trim(),
                Description = NullIfWhiteSpace(description),
                Now = UtcNow(),
                actor.TenantReference,
                GroupId = groupId,
                ExpectedRowVersion = expectedRowVersion
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        if (changed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        await WriteAuditAsync(
            transaction,
            actor,
            "document.group.updated",
            "DocumentGroup",
            groupId,
            "success",
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetGroupAsync(actor.TenantReference!, groupId, cancellationToken);
    }

    public Task<bool> AddGroupMemberAsync(
        DocumentActorContext actor,
        string groupId,
        string documentId,
        CancellationToken cancellationToken) =>
        ChangeGroupMembershipAsync(actor, groupId, documentId, add: true, cancellationToken);

    public Task<bool> RemoveGroupMemberAsync(
        DocumentActorContext actor,
        string groupId,
        string documentId,
        CancellationToken cancellationToken) =>
        ChangeGroupMembershipAsync(actor, groupId, documentId, add: false, cancellationToken);

    public async Task<IReadOnlyCollection<DocumentRecord>> ListDocumentsAsync(
        string tenantReference,
        string? groupId,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var sql = DocumentSelect;
        if (!string.IsNullOrWhiteSpace(groupId))
        {
            sql += """
                 INNER JOIN doc_DocumentGroupMembers gm
                    ON gm.TenantReference = d.TenantReference AND gm.DocumentId = d.DocumentId
                """;
        }

        sql += " WHERE d.TenantReference = @TenantReference";
        if (!string.IsNullOrWhiteSpace(groupId))
        {
            sql += " AND gm.DocumentGroupId = @GroupId";
        }

        sql += " ORDER BY d.CreatedAtUtc DESC";
        var rows = await connection.QueryAsync<DocumentRow>(new CommandDefinition(
            sql,
            new { TenantReference = tenantReference, GroupId = groupId },
            cancellationToken: cancellationToken));
        return rows.Select(ToDocument).ToArray();
    }

    public async Task<DocumentRecord?> GetDocumentAsync(
        string tenantReference,
        string documentId,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<DocumentRow>(new CommandDefinition(
            DocumentSelect + " WHERE d.TenantReference = @TenantReference AND d.DocumentId = @DocumentId",
            new { TenantReference = tenantReference, DocumentId = documentId },
            cancellationToken: cancellationToken));
        return row is null ? null : ToDocument(row);
    }

    public async Task<IReadOnlyCollection<DocumentVersionRecord>> GetDocumentVersionsAsync(
        string tenantReference,
        string documentId,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var rows = await connection.QueryAsync<DocumentVersionRow>(new CommandDefinition(
            VersionSelect + """
             WHERE TenantReference = @TenantReference AND DocumentId = @DocumentId
             ORDER BY VersionNumber DESC
            """,
            new { TenantReference = tenantReference, DocumentId = documentId },
            cancellationToken: cancellationToken));
        return rows.Select(ToVersion).ToArray();
    }

    public async Task<DocumentVersionRecord?> GetDocumentVersionAsync(
        string tenantReference,
        string documentId,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<DocumentVersionRow>(new CommandDefinition(
            VersionSelect + """
             WHERE TenantReference = @TenantReference
               AND DocumentId = @DocumentId
               AND VersionNumber = @VersionNumber
            """,
            new { TenantReference = tenantReference, DocumentId = documentId, VersionNumber = versionNumber },
            cancellationToken: cancellationToken));
        return row is null ? null : ToVersion(row);
    }

    public async Task<IReadOnlyCollection<DocumentReviewDecisionRecord>> GetVersionReviewHistoryAsync(
        string tenantReference,
        string documentId,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var rows = await connection.QueryAsync<ReviewDecisionRow>(new CommandDefinition(
            """
            SELECT d.ReviewDecisionId,
                   d.DocumentId,
                   d.DocumentVersionId,
                   d.DecisionCode,
                   d.ActorReference,
                   d.Reason,
                   d.PolicyVersionId,
                   d.OccurredAtUtc
            FROM doc_VersionReviewDecisions d
            JOIN doc_DocumentVersions v
              ON v.TenantReference = d.TenantReference
             AND v.DocumentId = d.DocumentId
             AND v.DocumentVersionId = d.DocumentVersionId
            WHERE d.TenantReference = @TenantReference
              AND d.DocumentId = @DocumentId
              AND v.VersionNumber = @VersionNumber
            ORDER BY d.OccurredAtUtc, d.ReviewDecisionId
            """,
            new { TenantReference = tenantReference, DocumentId = documentId, VersionNumber = versionNumber },
            cancellationToken: cancellationToken));
        return rows.Select(row => new DocumentReviewDecisionRecord(
            row.ReviewDecisionId,
            row.DocumentId,
            row.DocumentVersionId,
            row.DecisionCode,
            row.ActorReference,
            row.Reason,
            row.PolicyVersionId,
            DateTimeOffset.Parse(row.OccurredAtUtc))).ToArray();
    }

    private async Task<bool> ChangeGroupMembershipAsync(
        DocumentActorContext actor,
        string groupId,
        string documentId,
        bool add,
        CancellationToken cancellationToken)
    {
        EnsureTenant(actor);
        EnsureSqlite();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var exists = await transaction.Connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*)
            FROM doc_DocumentGroups g
            JOIN doc_Documents d ON d.TenantReference = g.TenantReference
            WHERE g.TenantReference = @TenantReference
              AND g.DocumentGroupId = @GroupId
              AND d.DocumentId = @DocumentId
            """,
            new { actor.TenantReference, GroupId = groupId, DocumentId = documentId },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        if (exists != 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        if (add)
        {
            await transaction.Connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT OR IGNORE INTO doc_DocumentGroupMembers
                    (TenantReference, DocumentGroupId, DocumentId, AddedByActorReference, AddedAtUtc)
                VALUES (@TenantReference, @GroupId, @DocumentId, @ActorReference, @Now)
                """,
                new
                {
                    actor.TenantReference,
                    GroupId = groupId,
                    DocumentId = documentId,
                    actor.ActorReference,
                    Now = UtcNow()
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));
        }
        else
        {
            await transaction.Connection.ExecuteAsync(new CommandDefinition(
                """
                DELETE FROM doc_DocumentGroupMembers
                WHERE TenantReference = @TenantReference
                  AND DocumentGroupId = @GroupId
                  AND DocumentId = @DocumentId
                """,
                new { actor.TenantReference, GroupId = groupId, DocumentId = documentId },
                transaction.Transaction,
                cancellationToken: cancellationToken));
        }

        await WriteAuditAsync(
            transaction,
            actor,
            add ? "document.group.member.added" : "document.group.member.removed",
            "DocumentGroup",
            groupId,
            "success",
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task WriteAuditAsync(
        IUnitOfWorkTransaction transaction,
        DocumentActorContext actor,
        string actionCode,
        string entityType,
        string? entityIdentifier,
        string outcome,
        string? safeCode,
        CancellationToken cancellationToken)
    {
        var metadata = safeCode is null ? null : JsonSerializer.Serialize(new { code = safeCode });
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO doc_DocumentAuditEvents
                (DocumentAuditEventId, ScopeCode, TenantReference, ActorServiceAccountId,
                 ActorReference, ActionCode, EntityType, EntityIdentifier, Outcome,
                 SafeMetadataJson, CorrelationId, OccurredAtUtc)
            VALUES
                (@Id, @ScopeCode, @TenantReference, @ServiceAccountId,
                 @ActorReference, @ActionCode, @EntityType, @EntityIdentifier, @Outcome,
                 @Metadata, @CorrelationId, @Now)
            """,
            new
            {
                Id = Guid.NewGuid().ToString("N"),
                actor.ScopeCode,
                actor.TenantReference,
                ServiceAccountId = Guid.Parse(actor.ServiceAccountId).ToString("D"),
                actor.ActorReference,
                ActionCode = actionCode,
                EntityType = entityType,
                EntityIdentifier = entityIdentifier,
                Outcome = outcome,
                Metadata = metadata,
                actor.CorrelationId,
                Now = UtcNow()
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
    }

    private static string UtcNow() => DateTimeOffset.UtcNow.ToString("O");

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void EnsureSqlite()
    {
        if (providerOptions.Provider != DatabaseProvider.Sqlite)
        {
            throw new DocumentRequestException(
                503,
                "document-storage-unavailable",
                "Document management is unavailable.");
        }

    }

    private static void EnsureTenant(DocumentActorContext actor)
    {
        if (actor.ScopeCode != "TENANT" || string.IsNullOrWhiteSpace(actor.TenantReference))
        {
            throw new DocumentRequestException(
                401,
                "verified-tenant-context-required",
                "A verified tenant identity is required.");
        }
    }

    private static DocumentGroupRecord ToGroup(DocumentGroupRow row) => new(
        row.GroupId,
        row.GroupName,
        row.Description,
        checked((int)row.DocumentCount),
        checked((int)row.RowVersion),
        DateTimeOffset.Parse(row.CreatedAtUtc),
        row.UpdatedAtUtc is null ? null : DateTimeOffset.Parse(row.UpdatedAtUtc));

    private static DocumentRecord ToDocument(DocumentRow row) => new(
        row.DocumentId,
        row.DocumentTypeCode,
        row.Sha256,
        row.ContentLength,
        checked((int)row.CurrentVersionNumber),
        row.CurrentReviewStatus,
        checked((int)row.VersionCount),
        row.SanitizedFileName,
        DateTimeOffset.Parse(row.CreatedAtUtc));

    private static DocumentVersionRecord ToVersion(DocumentVersionRow row) => new(
        row.DocumentId,
        row.DocumentVersionId,
        checked((int)row.VersionNumber),
        row.PredecessorVersionId,
        row.Sha256,
        row.ContentLength,
        row.SanitizedFileName,
        row.PrivateObjectReference,
        row.ReviewStatusCode,
        DateTimeOffset.Parse(row.CreatedAtUtc));

    private const string GroupSelect = """
        SELECT g.DocumentGroupId AS GroupId,
               g.GroupName,
               g.Description,
               (SELECT COUNT(*) FROM doc_DocumentGroupMembers m
                WHERE m.TenantReference = g.TenantReference
                  AND m.DocumentGroupId = g.DocumentGroupId) AS DocumentCount,
               g.RowVersion,
               g.CreatedAtUtc,
               g.UpdatedAtUtc
        FROM doc_DocumentGroups g
        """;

    private const string DocumentSelect = """
        SELECT d.DocumentId,
               d.DocumentTypeCode,
               d.Sha256,
               d.ContentLength,
               d.CurrentVersionNumber,
               v.ReviewStatusCode AS CurrentReviewStatus,
               (SELECT COUNT(*) FROM doc_DocumentVersions allv
                WHERE allv.TenantReference = d.TenantReference
                  AND allv.DocumentId = d.DocumentId) AS VersionCount,
               v.SanitizedFileName,
               d.CreatedAtUtc
        FROM doc_Documents d
        JOIN doc_DocumentVersions v
          ON v.TenantReference = d.TenantReference
         AND v.DocumentId = d.DocumentId
         AND v.VersionNumber = d.CurrentVersionNumber
        """;

    private const string VersionSelect = """
        SELECT DocumentId,
               DocumentVersionId,
               VersionNumber,
               PredecessorVersionId,
               Sha256,
               ContentLength,
               SanitizedFileName,
               PrivateObjectReference,
               ReviewStatusCode,
               CreatedAtUtc
        FROM doc_DocumentVersions
        """;

    private sealed class DocumentTypeRow
    {
        public required string Code { get; init; }
        public required string DisplayName { get; init; }
        public long IsActive { get; init; }
    }

    private sealed class DocumentGroupRow
    {
        public required string GroupId { get; init; }
        public required string GroupName { get; init; }
        public string? Description { get; init; }
        public long DocumentCount { get; init; }
        public long RowVersion { get; init; }
        public required string CreatedAtUtc { get; init; }
        public string? UpdatedAtUtc { get; init; }
    }

    private sealed class DocumentRow
    {
        public required string DocumentId { get; init; }
        public required string DocumentTypeCode { get; init; }
        public required string Sha256 { get; init; }
        public long ContentLength { get; init; }
        public long CurrentVersionNumber { get; init; }
        public required string CurrentReviewStatus { get; init; }
        public long VersionCount { get; init; }
        public required string SanitizedFileName { get; init; }
        public required string CreatedAtUtc { get; init; }
    }

    private sealed class DocumentVersionRow
    {
        public required string DocumentId { get; init; }
        public required string DocumentVersionId { get; init; }
        public long VersionNumber { get; init; }
        public string? PredecessorVersionId { get; init; }
        public required string Sha256 { get; init; }
        public long ContentLength { get; init; }
        public required string SanitizedFileName { get; init; }
        public required string PrivateObjectReference { get; init; }
        public required string ReviewStatusCode { get; init; }
        public required string CreatedAtUtc { get; init; }
    }

    private sealed class ReviewDecisionRow
    {
        public required string ReviewDecisionId { get; init; }
        public required string DocumentId { get; init; }
        public required string DocumentVersionId { get; init; }
        public required string DecisionCode { get; init; }
        public required string ActorReference { get; init; }
        public string? Reason { get; init; }
        public required string PolicyVersionId { get; init; }
        public required string OccurredAtUtc { get; init; }
    }
}
