using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using Microsoft.Data.Sqlite;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed partial class DocumentManagementRepository
{
    public async Task<DocumentUploadBatchResult> UploadBatchAsync(
        DocumentActorContext actor,
        string idempotencyKey,
        string requestFingerprint,
        string? groupId,
        IReadOnlyCollection<DocumentUploadInput> items,
        CancellationToken cancellationToken)
    {
        EnsureTenant(actor);
        EnsureSqlite();
        if (items.Count is < 1 or > 10
            || !IsSha256(requestFingerprint)
            || string.IsNullOrWhiteSpace(idempotencyKey)
            || idempotencyKey.Length > 128
            || items.Any(item => item.ItemNumber is < 1 or > 10)
            || !items.Select(item => item.ItemNumber)
                .Order()
                .SequenceEqual(Enumerable.Range(1, items.Count)))
        {
            throw new DocumentRequestException(400, "invalid-upload-batch", "The upload request is invalid.");
        }

        var existingBatch = await FindBatchAsync(
            actor.TenantReference!,
            actor.ActorReference,
            idempotencyKey,
            cancellationToken);
        if (existingBatch is not null)
        {
            EnsureBatchReplayMatches(existingBatch, requestFingerprint, groupId);
        }
        else
        {
            try
            {
                await CreatePendingBatchAsync(
                    actor,
                    idempotencyKey,
                    requestFingerprint,
                    groupId,
                    items,
                    cancellationToken);
            }
            catch (SqliteException)
            {
                existingBatch = await FindBatchAsync(
                    actor.TenantReference!,
                    actor.ActorReference,
                    idempotencyKey,
                    cancellationToken);
                if (existingBatch is null)
                {
                    throw;
                }

                EnsureBatchReplayMatches(existingBatch, requestFingerprint, groupId);
            }
        }

        var isReplay = existingBatch is not null;
        var batch = existingBatch
            ?? await FindBatchAsync(actor.TenantReference!, actor.ActorReference, idempotencyKey, cancellationToken)
            ?? throw new InvalidOperationException("The durable upload batch could not be reloaded.");
        var storedItems = await GetBatchItemsAsync(actor.TenantReference!, batch.UploadBatchId, cancellationToken);
        foreach (var storedItem in storedItems.Where(item => item.StatusCode == "PENDING"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = items.SingleOrDefault(item => item.ItemNumber == storedItem.ItemNumber);
            if (input is null || input.Content is null)
            {
                await FailUploadItemAsync(actor, storedItem.UploadBatchItemId, "retry-content-required", cancellationToken);
                continue;
            }

            var duplicate = await FindDocumentByHashAsync(actor.TenantReference!, input.Sha256!, cancellationToken);
            if (duplicate is not null)
            {
                await CompleteDuplicateAsync(
                    actor,
                    batch,
                    storedItem,
                    duplicate,
                    input,
                    cancellationToken);
                continue;
            }

            try
            {
                if (input.Content.CanSeek)
                {
                    input.Content.Position = 0;
                }

                await objectStorage.PutAsync(
                    storedItem.PrivateObjectReference!,
                    input.Content,
                    input.ContentLength,
                    input.Sha256!,
                    cancellationToken);
                await CompleteStoredItemAsync(actor, batch, storedItem, input, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (SqliteException)
            {
                await objectStorage.DeleteAsync(storedItem.PrivateObjectReference!, CancellationToken.None);
                var concurrentDuplicate = await FindDocumentByHashAsync(
                    actor.TenantReference!,
                    input.Sha256!,
                    cancellationToken);
                if (concurrentDuplicate is not null)
                {
                    await CompleteDuplicateAsync(
                        actor,
                        batch,
                        storedItem,
                        concurrentDuplicate,
                        input,
                        cancellationToken);
                }
                else
                {
                    await FailUploadItemAsync(actor, storedItem.UploadBatchItemId, "metadata-save-failed", cancellationToken);
                }
            }
            catch
            {
                await objectStorage.DeleteAsync(storedItem.PrivateObjectReference!, CancellationToken.None);
                await FailUploadItemAsync(actor, storedItem.UploadBatchItemId, "private-storage-failed", cancellationToken);
            }
        }

        await CompleteBatchAsync(actor, batch.UploadBatchId, cancellationToken);
        var finalBatch = await FindBatchByIdAsync(actor.TenantReference!, batch.UploadBatchId, cancellationToken)
            ?? throw new InvalidOperationException("The durable upload batch could not be reloaded.");
        var finalItems = await GetBatchItemsAsync(actor.TenantReference!, batch.UploadBatchId, cancellationToken);
        return new DocumentUploadBatchResult(
            finalBatch.UploadBatchId,
            finalBatch.StatusCode,
            isReplay,
            finalItems.Select(item => new DocumentUploadItemResult(
                checked((int)item.ItemNumber),
                item.StatusCode,
                item.ResultCode,
                item.DocumentId,
                item.VersionNumber)).ToArray());
    }

    public async Task<DocumentVersionRecord?> CreateDocumentVersionAsync(
        DocumentActorContext actor,
        string documentId,
        int expectedCurrentVersion,
        string idempotencyKey,
        string requestFingerprint,
        DocumentUploadInput input,
        CancellationToken cancellationToken)
    {
        EnsureTenant(actor);
        EnsureSqlite();
        if (input.Content is null
            || input.ValidationErrorCode is not null
            || !IsSha256(input.Sha256)
            || !IsSha256(requestFingerprint)
            || idempotencyKey.Length is < 1 or > 128
            || !HasValidUploadMetadata(input))
        {
            throw new DocumentRequestException(400, "invalid-document-version", "The document version request is invalid.");
        }

        var existing = await FindVersionByIdempotencyAsync(
            actor.TenantReference!,
            documentId,
            actor.ActorReference,
            idempotencyKey,
            cancellationToken);
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestFingerprint, requestFingerprint, StringComparison.Ordinal))
            {
                throw new DocumentRequestException(
                    409,
                    "idempotency-key-reused",
                    "The idempotency key was already used for a different version request.");
            }

            return await GetDocumentVersionAsync(
                actor.TenantReference!,
                documentId,
                checked((int)existing.VersionNumber),
                cancellationToken);
        }

        var current = await GetDocumentAsync(actor.TenantReference!, documentId, cancellationToken);
        if (current is null)
        {
            return null;
        }

        if (!string.Equals(current.DocumentTypeCode, input.DocumentTypeCode, StringComparison.Ordinal))
        {
            throw new DocumentRequestException(
                400,
                "document-type-mismatch",
                "A version must retain the document type.");
        }

        if (current.CurrentVersionNumber != expectedCurrentVersion)
        {
            throw new DocumentRequestException(409, "document-version-conflict", "The document has changed.");
        }

        var predecessor = await GetDocumentVersionAsync(
            actor.TenantReference!,
            documentId,
            expectedCurrentVersion,
            cancellationToken);
        if (predecessor is null)
        {
            return null;
        }

        var versionId = Guid.NewGuid().ToString("N");
        var storageReference = objectStorage.CreatePrivateReference(
            actor.TenantReference!,
            documentId,
            versionId);
        if (input.Content.CanSeek)
        {
            input.Content.Position = 0;
        }

        await objectStorage.PutAsync(
            storageReference,
            input.Content,
            input.ContentLength,
            input.Sha256!,
            cancellationToken);

        try
        {
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
            await transaction.Connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO doc_DocumentVersions
                    (DocumentVersionId, TenantReference, DocumentId, VersionNumber,
                     PredecessorVersionId, Sha256, IdempotencyKey, RequestFingerprint,
                     ContentType, ContentLength, SanitizedFileName, PrivateObjectReference,
                     ReviewStatusCode, CreatedByActorReference, CreatedAtUtc)
                VALUES
                    (@VersionId, @TenantReference, @DocumentId, @VersionNumber,
                     @PredecessorVersionId, @Sha256, @IdempotencyKey, @RequestFingerprint,
                     'application/pdf', @ContentLength, @FileName, @ObjectReference,
                     'PENDING_REVIEW', @ActorReference, @Now)
                """,
                new
                {
                    VersionId = versionId,
                    actor.TenantReference,
                    DocumentId = documentId,
                    VersionNumber = expectedCurrentVersion + 1,
                    PredecessorVersionId = predecessor.DocumentVersionId,
                    input.Sha256,
                    IdempotencyKey = idempotencyKey,
                    RequestFingerprint = requestFingerprint,
                    input.ContentLength,
                    FileName = input.SanitizedFileName,
                    ObjectReference = storageReference,
                    actor.ActorReference,
                    Now = UtcNow()
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));
            var changed = await transaction.Connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE doc_Documents
                SET CurrentVersionNumber = @NewVersion,
                    Sha256 = @Sha256,
                    ContentLength = @ContentLength
                WHERE TenantReference = @TenantReference
                  AND DocumentId = @DocumentId
                  AND CurrentVersionNumber = @ExpectedVersion
                """,
                new
                {
                    actor.TenantReference,
                    DocumentId = documentId,
                    NewVersion = expectedCurrentVersion + 1,
                    ExpectedVersion = expectedCurrentVersion,
                    input.Sha256,
                    input.ContentLength
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));
            if (changed != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                await objectStorage.DeleteAsync(storageReference, CancellationToken.None);
                throw new DocumentRequestException(
                    409,
                    "document-version-conflict",
                    "The document has changed.");
            }

            await WriteAuditAsync(
                transaction,
                actor,
                "document.version.created",
                "DocumentVersion",
                versionId,
                "success",
                null,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (SqliteException)
        {
            await objectStorage.DeleteAsync(storageReference, CancellationToken.None);
            var raced = await FindVersionByIdempotencyAsync(
                actor.TenantReference!,
                documentId,
                actor.ActorReference,
                idempotencyKey,
                cancellationToken);
            if (raced is not null && raced.RequestFingerprint == requestFingerprint)
            {
                return await GetDocumentVersionAsync(
                    actor.TenantReference!,
                    documentId,
                    checked((int)raced.VersionNumber),
                    cancellationToken);
            }

            throw new DocumentRequestException(
                409,
                "document-version-conflict",
                "The document has changed.");
        }

        return await GetDocumentVersionAsync(
            actor.TenantReference!,
            documentId,
            expectedCurrentVersion + 1,
            cancellationToken);
    }

    public async Task<DocumentVersionRecord?> ReviewVersionAsync(
        DocumentActorContext actor,
        string documentId,
        int versionNumber,
        string decisionCode,
        string? reason,
        string policyVersionId,
        CancellationToken cancellationToken)
    {
        EnsureTenant(actor);
        EnsureSqlite();
        var current = await GetDocumentVersionAsync(
            actor.TenantReference!,
            documentId,
            versionNumber,
            cancellationToken);
        if (current is null)
        {
            return null;
        }

        if (current.ReviewStatus != "PENDING_REVIEW")
        {
            throw new DocumentRequestException(
                409,
                "version-already-reviewed",
                "A new document version is required for another review decision.");
        }

        var status = decisionCode == "APPROVE" ? "APPROVED" : "REJECTED";
        var versionId = current.DocumentVersionId;
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var updated = await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE doc_DocumentVersions
            SET ReviewStatusCode = @Status
            WHERE TenantReference = @TenantReference
              AND DocumentId = @DocumentId
              AND DocumentVersionId = @VersionId
              AND ReviewStatusCode = 'PENDING_REVIEW'
            """,
            new
            {
                actor.TenantReference,
                DocumentId = documentId,
                VersionId = versionId,
                Status = status
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        if (updated != 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new DocumentRequestException(
                409,
                "version-already-reviewed",
                "A new document version is required for another review decision.");
        }

        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO doc_VersionReviewDecisions
                (ReviewDecisionId, TenantReference, DocumentId, DocumentVersionId,
                 DecisionCode, ActorReference, Reason, PolicyVersionId, OccurredAtUtc)
            VALUES
                (@DecisionId, @TenantReference, @DocumentId, @VersionId,
                 @DecisionCode, @ActorReference, @Reason, @PolicyVersionId, @Now)
            """,
            new
            {
                DecisionId = Guid.NewGuid().ToString("N"),
                actor.TenantReference,
                DocumentId = documentId,
                VersionId = versionId,
                DecisionCode = decisionCode,
                actor.ActorReference,
                Reason = NullIfWhiteSpace(reason),
                PolicyVersionId = policyVersionId,
                Now = UtcNow()
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            $"document.version.{decisionCode.ToLowerInvariant()}",
            "DocumentVersion",
            versionId,
            "success",
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetDocumentVersionAsync(actor.TenantReference!, documentId, versionNumber, cancellationToken);
    }

    private async Task CreatePendingBatchAsync(
        DocumentActorContext actor,
        string idempotencyKey,
        string fingerprint,
        string? groupId,
        IReadOnlyCollection<DocumentUploadInput> items,
        CancellationToken cancellationToken)
    {
        var batchId = Guid.NewGuid().ToString("N");
        var now = UtcNow();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(groupId))
        {
            var groupExists = await transaction.Connection.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT COUNT(*) FROM doc_DocumentGroups
                WHERE TenantReference = @TenantReference AND DocumentGroupId = @GroupId
                """,
                new { actor.TenantReference, GroupId = groupId },
                transaction.Transaction,
                cancellationToken: cancellationToken));
            if (groupExists != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                throw new DocumentRequestException(404, "document-group-not-found", "The document group was not found.");
            }
        }

        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO doc_DocumentUploadBatches
                (UploadBatchId, TenantReference, ActorReference, IdempotencyKey,
                 RequestFingerprint, DocumentGroupId, StatusCode, CreatedAtUtc)
            VALUES
                (@BatchId, @TenantReference, @ActorReference, @IdempotencyKey,
                 @Fingerprint, @GroupId, 'PROCESSING', @Now)
            """,
            new
            {
                BatchId = batchId,
                actor.TenantReference,
                ActorReference = actor.ActorReference,
                IdempotencyKey = idempotencyKey,
                Fingerprint = fingerprint,
                GroupId = groupId,
                Now = now
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));

        foreach (var item in items.OrderBy(item => item.ItemNumber))
        {
            var typeExists = await transaction.Connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM mst_DocumentTypes WHERE DocumentTypeCode = @Code AND IsActive = 1",
                new { Code = item.DocumentTypeCode },
                transaction.Transaction,
                cancellationToken: cancellationToken));
            var resultCode = NormalizeUploadErrorCode(item.ValidationErrorCode)
                ?? ValidateUploadMetadata(item);
            if (typeExists != 1)
            {
                resultCode ??= "unsupported-document-type";
            }

            var itemStatus = resultCode is null ? "PENDING" : "FAILED";
            var pendingDocumentId = itemStatus == "PENDING" ? Guid.NewGuid().ToString("N") : null;
            var pendingDocumentVersionId = itemStatus == "PENDING" ? Guid.NewGuid().ToString("N") : null;
            var objectReference = itemStatus == "PENDING"
                ? objectStorage.CreatePrivateReference(
                    actor.TenantReference!,
                    pendingDocumentId!,
                    pendingDocumentVersionId!)
                : null;
            var storedType = typeExists == 1 ? item.DocumentTypeCode : "INVOICE";
            long? contentLength = item.ContentLength is >= 0 and <= 20 * 1024 * 1024
                ? item.ContentLength
                : null;

            await transaction.Connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO doc_DocumentUploadBatchItems
                    (UploadBatchItemId, TenantReference, UploadBatchId, ItemNumber,
                     DocumentTypeCode, SanitizedFileName, Sha256, ContentLength,
                     ContentType, PrivateObjectReference, PendingDocumentId,
                     PendingDocumentVersionId, DocumentId, DocumentVersionId,
                     StatusCode, ResultCode)
                VALUES
                    (@ItemId, @TenantReference, @BatchId, @ItemNumber,
                     @DocumentTypeCode, @FileName, @Sha256, @ContentLength,
                     @ContentType, @ObjectReference, @PendingDocumentId,
                     @PendingDocumentVersionId, @DocumentId, @VersionId,
                     @Status, @ResultCode)
                """,
                new
                {
                    ItemId = Guid.NewGuid().ToString("N"),
                    actor.TenantReference,
                    BatchId = batchId,
                    item.ItemNumber,
                    DocumentTypeCode = storedType,
                    FileName = item.SanitizedFileName,
                    Sha256 = itemStatus == "PENDING" ? item.Sha256 : null,
                    ContentLength = itemStatus == "PENDING" ? contentLength : null,
                    ContentType = item.ContentType == "application/pdf" ? item.ContentType : null,
                    ObjectReference = objectReference,
                    PendingDocumentId = pendingDocumentId,
                    PendingDocumentVersionId = pendingDocumentVersionId,
                    DocumentId = (string?)null,
                    VersionId = (string?)null,
                    Status = itemStatus,
                    ResultCode = resultCode
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));

            if (itemStatus == "FAILED")
            {
                await WriteAuditAsync(
                    transaction,
                    actor,
                    "document.upload.item-rejected",
                    "UploadBatchItem",
                    null,
                    "failure",
                    resultCode,
                    cancellationToken);
            }
        }

        await WriteAuditAsync(
            transaction,
            actor,
            "document.upload.batch-created",
            "DocumentUploadBatch",
            batchId,
            "success",
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task CompleteStoredItemAsync(
        DocumentActorContext actor,
        UploadBatchRow batch,
        UploadBatchItemRow item,
        DocumentUploadInput input,
        CancellationToken cancellationToken)
    {
        var documentId = item.PendingDocumentId
            ?? throw new InvalidOperationException("The pending upload document identifier is missing.");
        var documentVersionId = item.PendingDocumentVersionId
            ?? throw new InvalidOperationException("The pending upload version identifier is missing.");
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO doc_Documents
                (DocumentId, TenantReference, DocumentTypeCode, Sha256, ContentType,
                 ContentLength, CurrentVersionNumber, CreatedByActorReference, CreatedAtUtc)
            VALUES
                (@DocumentId, @TenantReference, @DocumentTypeCode, @Sha256, 'application/pdf',
                 @ContentLength, 1, @ActorReference, @Now)
            """,
            new
            {
                DocumentId = documentId,
                actor.TenantReference,
                DocumentTypeCode = input.DocumentTypeCode,
                Sha256 = input.Sha256,
                input.ContentLength,
                ActorReference = actor.ActorReference,
                Now = UtcNow()
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO doc_DocumentVersions
                (DocumentVersionId, TenantReference, DocumentId, VersionNumber,
                 PredecessorVersionId, Sha256, ContentType, ContentLength,
                 SanitizedFileName, PrivateObjectReference, ReviewStatusCode,
                 CreatedByActorReference, CreatedAtUtc)
            VALUES
                (@VersionId, @TenantReference, @DocumentId, 1, NULL, @Sha256,
                 'application/pdf', @ContentLength, @FileName, @ObjectReference,
                 'PENDING_REVIEW', @ActorReference, @Now)
            """,
            new
            {
                VersionId = documentVersionId,
                actor.TenantReference,
                DocumentId = documentId,
                Sha256 = input.Sha256,
                input.ContentLength,
                FileName = input.SanitizedFileName,
                ObjectReference = item.PrivateObjectReference,
                ActorReference = actor.ActorReference,
                Now = UtcNow()
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        if (batch.DocumentGroupId is not null)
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
                    GroupId = batch.DocumentGroupId,
                    DocumentId = documentId,
                    ActorReference = actor.ActorReference,
                    Now = UtcNow()
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));
        }

        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE doc_DocumentUploadBatchItems
            SET StatusCode = 'STORED',
                ResultCode = NULL,
                DocumentId = @DocumentId,
                DocumentVersionId = @DocumentVersionId,
                VersionNumber = 1
            WHERE TenantReference = @TenantReference
              AND UploadBatchItemId = @ItemId
              AND StatusCode = 'PENDING'
            """,
            new
            {
                actor.TenantReference,
                ItemId = item.UploadBatchItemId,
                DocumentId = documentId,
                DocumentVersionId = documentVersionId
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            "document.upload.stored",
            "Document",
            documentId,
            "success",
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task CompleteDuplicateAsync(
        DocumentActorContext actor,
        UploadBatchRow batch,
        UploadBatchItemRow item,
        DuplicateDocumentRow duplicate,
        DocumentUploadInput input,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        if (batch.DocumentGroupId is not null)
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
                    GroupId = batch.DocumentGroupId,
                    DocumentId = duplicate.DocumentId,
                    ActorReference = actor.ActorReference,
                    Now = UtcNow()
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));
        }

        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE doc_DocumentUploadBatchItems
            SET StatusCode = 'DUPLICATE', ResultCode = 'duplicate-content',
                DocumentId = @DocumentId, DocumentVersionId = @DocumentVersionId,
                VersionNumber = @VersionNumber
            WHERE TenantReference = @TenantReference
              AND UploadBatchItemId = @ItemId
              AND StatusCode = 'PENDING'
            """,
            new
            {
                actor.TenantReference,
                ItemId = item.UploadBatchItemId,
                duplicate.DocumentId,
                duplicate.DocumentVersionId,
                duplicate.VersionNumber
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            "document.upload.duplicate",
            "Document",
            duplicate.DocumentId,
            "success",
            "duplicate-content",
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (item.PrivateObjectReference is not null)
        {
            await objectStorage.DeleteAsync(item.PrivateObjectReference, CancellationToken.None);
        }
    }

    private async Task FailUploadItemAsync(
        DocumentActorContext actor,
        string itemId,
        string resultCode,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE doc_DocumentUploadBatchItems
            SET StatusCode = 'FAILED', ResultCode = @ResultCode
            WHERE TenantReference = @TenantReference
              AND UploadBatchItemId = @ItemId
              AND StatusCode = 'PENDING'
            """,
            new { actor.TenantReference, ItemId = itemId, ResultCode = resultCode },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            "document.upload.item-failed",
            "UploadBatchItem",
            null,
            "failure",
            resultCode,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task CompleteBatchAsync(
        DocumentActorContext actor,
        string batchId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var counts = await transaction.Connection.QuerySingleAsync<UploadCounts>(new CommandDefinition(
            """
            SELECT COUNT(*) AS TotalCount,
                   SUM(CASE WHEN StatusCode IN ('STORED', 'DUPLICATE') THEN 1 ELSE 0 END) AS SuccessCount,
                   SUM(CASE WHEN StatusCode = 'FAILED' THEN 1 ELSE 0 END) AS FailureCount
            FROM doc_DocumentUploadBatchItems
            WHERE TenantReference = @TenantReference AND UploadBatchId = @BatchId
            """,
            new { actor.TenantReference, BatchId = batchId },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        var status = counts.FailureCount == 0
            ? "COMPLETED"
            : counts.SuccessCount == 0
                ? "FAILED"
                : "PARTIAL";
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE doc_DocumentUploadBatches
            SET StatusCode = @Status, CompletedAtUtc = @Now
            WHERE TenantReference = @TenantReference
              AND UploadBatchId = @BatchId
              AND StatusCode = 'PROCESSING'
            """,
            new { actor.TenantReference, BatchId = batchId, Status = status, Now = UtcNow() },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            "document.upload.batch-completed",
            "DocumentUploadBatch",
            batchId,
            status == "FAILED" ? "failure" : "success",
            status == "COMPLETED" ? null : status.ToLowerInvariant(),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<UploadBatchRow?> FindBatchAsync(
        string tenantReference,
        string actorReference,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<UploadBatchRow>(new CommandDefinition(
            """
            SELECT UploadBatchId, RequestFingerprint, DocumentGroupId, StatusCode
            FROM doc_DocumentUploadBatches
            WHERE TenantReference = @TenantReference
              AND ActorReference = @ActorReference
              AND IdempotencyKey = @IdempotencyKey
            """,
            new { TenantReference = tenantReference, ActorReference = actorReference, IdempotencyKey = idempotencyKey },
            cancellationToken: cancellationToken));
    }

    private static void EnsureBatchReplayMatches(
        UploadBatchRow batch,
        string requestFingerprint,
        string? groupId)
    {
        if (!string.Equals(batch.RequestFingerprint, requestFingerprint, StringComparison.Ordinal)
            || !string.Equals(batch.DocumentGroupId, groupId, StringComparison.Ordinal))
        {
            throw new DocumentRequestException(
                409,
                "idempotency-key-reused",
                "The idempotency key was already used for a different request.");
        }
    }

    private async Task<UploadBatchRow?> FindBatchByIdAsync(
        string tenantReference,
        string batchId,
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<UploadBatchRow>(new CommandDefinition(
            """
            SELECT UploadBatchId, RequestFingerprint, DocumentGroupId, StatusCode
            FROM doc_DocumentUploadBatches
            WHERE TenantReference = @TenantReference AND UploadBatchId = @BatchId
            """,
            new { TenantReference = tenantReference, BatchId = batchId },
            cancellationToken: cancellationToken));
    }

    private async Task<IReadOnlyCollection<UploadBatchItemRow>> GetBatchItemsAsync(
        string tenantReference,
        string batchId,
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        var rows = await connection.QueryAsync<UploadBatchItemRow>(new CommandDefinition(
            """
            SELECT UploadBatchItemId, ItemNumber, Sha256, ContentLength, PrivateObjectReference,
                   PendingDocumentId, PendingDocumentVersionId, DocumentId, DocumentVersionId,
                   VersionNumber, StatusCode, ResultCode
            FROM doc_DocumentUploadBatchItems
            WHERE TenantReference = @TenantReference AND UploadBatchId = @BatchId
            ORDER BY ItemNumber
            """,
            new { TenantReference = tenantReference, BatchId = batchId },
            cancellationToken: cancellationToken));
        return rows.ToArray();
    }

    private async Task<DuplicateDocumentRow?> FindDocumentByHashAsync(
        string tenantReference,
        string sha256,
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<DuplicateDocumentRow>(new CommandDefinition(
            """
            SELECT d.DocumentId, v.DocumentVersionId, v.VersionNumber
            FROM doc_DocumentVersions v
            JOIN doc_Documents d
              ON d.TenantReference = v.TenantReference
             AND d.DocumentId = v.DocumentId
            WHERE v.TenantReference = @TenantReference AND v.Sha256 = @Sha256
            """,
            new { TenantReference = tenantReference, Sha256 = sha256 },
            cancellationToken: cancellationToken));
    }

    private async Task<VersionIdempotencyRow?> FindVersionByIdempotencyAsync(
        string tenantReference,
        string documentId,
        string actorReference,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<VersionIdempotencyRow>(new CommandDefinition(
            """
            SELECT DocumentVersionId, VersionNumber, RequestFingerprint
            FROM doc_DocumentVersions
            WHERE TenantReference = @TenantReference
              AND DocumentId = @DocumentId
              AND CreatedByActorReference = @ActorReference
              AND IdempotencyKey = @IdempotencyKey
            """,
            new
            {
                TenantReference = tenantReference,
                DocumentId = documentId,
                ActorReference = actorReference,
                IdempotencyKey = idempotencyKey
            },
            cancellationToken: cancellationToken));
    }

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string? ValidateUploadMetadata(DocumentUploadInput input)
    {
        if (input.Content is null)
        {
            return "upload-content-required";
        }

        if (!IsSha256(input.Sha256))
        {
            return "invalid-sha256";
        }

        if (input.ContentLength is < 1 or > 20 * 1024 * 1024)
        {
            return "file-size-exceeded";
        }

        if (!string.Equals(input.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            return "unsupported-file-type";
        }

        return IsValidFileName(input.SanitizedFileName) ? null : "invalid-file-name";
    }

    private static string? NormalizeUploadErrorCode(string? value) =>
        value is "empty-file"
            or "file-size-exceeded"
            or "batch-size-exceeded"
            or "unsupported-file-type"
            or "invalid-pdf-content"
            or "invalid-file-name"
            ? value
            : value is null ? null : "invalid-upload-item";

    private static bool HasValidUploadMetadata(DocumentUploadInput input) =>
        input.ContentLength is >= 1 and <= 20 * 1024 * 1024
        && string.Equals(input.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase)
        && IsValidFileName(input.SanitizedFileName);

    private static bool IsValidFileName(string fileName) =>
        !string.IsNullOrWhiteSpace(fileName)
        && fileName.Length <= 180
        && !fileName.Contains('/') && !fileName.Contains('\\')
        && !fileName.Any(char.IsControl);

    private sealed class UploadBatchRow
    {
        public required string UploadBatchId { get; init; }
        public required string RequestFingerprint { get; init; }
        public string? DocumentGroupId { get; init; }
        public required string StatusCode { get; init; }
    }

    private sealed class UploadBatchItemRow
    {
        public required string UploadBatchItemId { get; init; }
        public long ItemNumber { get; init; }
        public string? Sha256 { get; init; }
        public long? ContentLength { get; init; }
        public string? PrivateObjectReference { get; init; }
        public string? PendingDocumentId { get; init; }
        public string? PendingDocumentVersionId { get; init; }
        public string? DocumentId { get; init; }
        public string? DocumentVersionId { get; init; }
        public int? VersionNumber { get; init; }
        public required string StatusCode { get; init; }
        public string? ResultCode { get; init; }
    }

    private sealed class DuplicateDocumentRow
    {
        public required string DocumentId { get; init; }
        public required string DocumentVersionId { get; init; }
        public int VersionNumber { get; init; }
    }

    private sealed class VersionIdempotencyRow
    {
        public required string DocumentVersionId { get; init; }
        public long VersionNumber { get; init; }
        public required string RequestFingerprint { get; init; }
    }

    private sealed class UploadCounts
    {
        public long TotalCount { get; init; }
        public long SuccessCount { get; init; }
        public long FailureCount { get; init; }
    }
}
