using System.Security.Cryptography;
using System.Text;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Abstractions.Storage;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Infrastructure.Configuration;
using KLOP.Core.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace KLOP.Core.IntegrationTests;

public sealed class DocumentManagementRepositoryTests
{
    [Fact]
    public async Task UploadsAreIdempotentTenantScopedAndDoNotCreateProcessingJobs()
    {
        var (path, repository, factory, storage, actor) = await CreateRepositoryAsync();
        try
        {
            var group = await repository.CreateGroupAsync(actor, "Invoices", null, default);
            var content = Encoding.UTF8.GetBytes("%PDF-1.7\ninvoice");
            var hash = Convert.ToHexStringLower(SHA256.HashData(content));
            const string fingerprint = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

            var first = await repository.UploadBatchAsync(
                actor,
                "upload-one",
                fingerprint,
                group.GroupId,
                [CreateInput(content, hash)],
                default);

            Assert.True(first.StatusCode == "COMPLETED", first.Items.Single().ResultCode);
            Assert.Equal("STORED", Assert.Single(first.Items).StatusCode);
            Assert.Single(await repository.ListDocumentsAsync(actor.TenantReference!, group.GroupId, default));
            var updatedGroup = await repository.UpdateGroupAsync(
                actor,
                group.GroupId,
                "Invoices 2026",
                null,
                group.RowVersion,
                default);
            Assert.Equal(2, updatedGroup!.RowVersion);
            Assert.Null(await repository.UpdateGroupAsync(
                actor,
                group.GroupId,
                "stale update",
                null,
                group.RowVersion,
                default));

            var replay = await repository.UploadBatchAsync(
                actor,
                "upload-one",
                fingerprint,
                group.GroupId,
                [CreateInput(content, hash)],
                default);
            Assert.True(replay.IsReplay);
            Assert.Equal(first.Items.Single().DocumentId, replay.Items.Single().DocumentId);

            var duplicate = await repository.UploadBatchAsync(
                actor,
                "upload-two",
                new string('b', 64),
                group.GroupId,
                [CreateInput(content, hash)],
                default);
            Assert.Equal("DUPLICATE", duplicate.Items.Single().StatusCode);
            Assert.Single(await repository.ListDocumentsAsync(actor.TenantReference!, group.GroupId, default));
            Assert.Null(await repository.GetDocumentAsync("another-tenant", first.Items.Single().DocumentId!, default));
            var otherTenantUpload = await repository.UploadBatchAsync(
                actor with { TenantReference = "another-tenant" },
                "other-tenant-upload",
                new string('d', 64),
                null,
                [CreateInput(content, hash)],
                default);
            Assert.Equal("STORED", otherTenantUpload.Items.Single().StatusCode);

            await using var connection = factory.CreateConnection();
            var jobTables = await connection.QueryAsync<string>(
                "SELECT name FROM sqlite_master WHERE type = 'table' AND (name LIKE '%Job%' OR name LIKE '%Outbox%')");
            Assert.Empty(jobTables);
            Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM doc_DocumentUploadBatchItems WHERE StatusCode = 'PENDING'"));
            Assert.True(storage.StoredCount > 0);
        }
        finally
        {
            DeleteDatabase(path);
        }
    }

    [Fact]
    public async Task MixedUploadBatchReturnsPerItemFailuresWithoutCancellingValidFiles()
    {
        var (path, repository, factory, _, actor) = await CreateRepositoryAsync();
        try
        {
            var validContent = Encoding.UTF8.GetBytes("%PDF-1.7\nvalid");
            var validHash = Convert.ToHexStringLower(SHA256.HashData(validContent));
            var invalid = new DocumentUploadInput(
                2,
                "INVOICE",
                "invalid.pdf",
                null,
                4,
                "text/plain",
                null,
                "unsupported-file-type");

            var batch = await repository.UploadBatchAsync(
                actor,
                "mixed-batch",
                new string('e', 64),
                null,
                [CreateInput(validContent, validHash), invalid],
                default);

            Assert.Equal("PARTIAL", batch.StatusCode);
            Assert.Equal(["STORED", "FAILED"], batch.Items.Select(item => item.StatusCode).ToArray());
            Assert.Equal("unsupported-file-type", batch.Items.Last().ResultCode);
            await using var connection = factory.CreateConnection();
            Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM doc_DocumentUploadBatchItems WHERE StatusCode = 'PENDING'"));
            Assert.Empty(await connection.QueryAsync(
                "SELECT name FROM sqlite_master WHERE type = 'table' AND (name LIKE '%Job%' OR name LIKE '%Outbox%')"));
        }
        finally
        {
            DeleteDatabase(path);
        }
    }

    [Fact]
    public async Task VersionsHaveIndependentReviewAndConfigurationIsScopedAndVersioned()
    {
        var (path, repository, factory, _, actor) = await CreateRepositoryAsync();
        try
        {
            var group = await repository.CreateGroupAsync(actor, "Inbound", "Tenant records", default);
            var firstContent = Encoding.UTF8.GetBytes("%PDF-1.7\nversion-1");
            var firstHash = Convert.ToHexStringLower(SHA256.HashData(firstContent));
            var upload = await repository.UploadBatchAsync(
                actor,
                "initial",
                new string('a', 64),
                group.GroupId,
                [CreateInput(firstContent, firstHash)],
                default);
            var documentId = upload.Items.Single().DocumentId!;

            Assert.False(await repository.AddGroupMemberAsync(
                actor with { TenantReference = "another-tenant" },
                group.GroupId,
                documentId,
                default));

            var nextContent = Encoding.UTF8.GetBytes("%PDF-1.7\nversion-2");
            var nextHash = Convert.ToHexStringLower(SHA256.HashData(nextContent));
            var version = await repository.CreateDocumentVersionAsync(
                actor,
                documentId,
                1,
                "version-two",
                new string('c', 64),
                CreateInput(nextContent, nextHash),
                default);
            Assert.Equal(2, version!.VersionNumber);
            Assert.Equal(nextHash, (await repository.GetDocumentAsync(
                actor.TenantReference!,
                documentId,
                default))!.Sha256);

            var policy = await repository.GetEffectiveConfigurationAsync(
                actor.TenantReference!,
                "REVIEW_POLICY",
                "default",
                default);
            Assert.NotNull(policy);
            var reviewedFirst = await repository.ReviewVersionAsync(
                actor,
                documentId,
                1,
                "APPROVE",
                null,
                policy.ConfigVersionId,
                default);
            Assert.Equal("APPROVED", reviewedFirst!.ReviewStatus);
            Assert.Equal(
                "APPROVE",
                Assert.Single(await repository.GetVersionReviewHistoryAsync(
                    actor.TenantReference!,
                    documentId,
                    1,
                    default)).DecisionCode);
            Assert.Equal(
                "PENDING_REVIEW",
                (await repository.GetDocumentVersionAsync(actor.TenantReference!, documentId, 2, default))!.ReviewStatus);

            const string policyJson = """{"reasonRequiredForRejection":true,"maxReasonLength":250}""";
            var draft = await repository.SaveConfigurationDraftAsync(
                actor,
                "TENANT",
                "REVIEW_POLICY",
                "default",
                policyJson,
                null,
                default);
            Assert.Equal(1, draft!.VersionNumber);
            await Assert.ThrowsAsync<DocumentRequestException>(() => repository.SaveConfigurationDraftAsync(
                actor,
                "TENANT",
                "REVIEW_POLICY",
                "default",
                policyJson,
                2,
                default));
            var published = await repository.PublishConfigurationAsync(
                actor,
                "TENANT",
                "REVIEW_POLICY",
                "default",
                draft.VersionNumber,
                default);
            Assert.Equal("PUBLISHED", published!.StatusCode);
            Assert.Equal(
                draft.ConfigVersionId,
                (await repository.GetEffectiveConfigurationAsync(
                    actor.TenantReference!,
                    "REVIEW_POLICY",
                    "default",
                    default))!.ConfigVersionId);

            var platformActor = actor with { ScopeCode = "PLATFORM", TenantReference = null };
            await Assert.ThrowsAsync<DocumentRequestException>(() => repository.GetConfigurationHistoryAsync(
                platformActor,
                "TENANT",
                "REVIEW_POLICY",
                "default",
                default));

            await using var connection = factory.CreateConnection();
            Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM doc_VersionReviewDecisions WHERE TenantReference = @Tenant AND DecisionCode = 'APPROVE'",
                new { Tenant = actor.TenantReference }));
            Assert.Empty(await connection.QueryAsync(
                "SELECT name FROM sqlite_master WHERE type = 'table' AND (name LIKE '%Job%' OR name LIKE '%Outbox%')"));
            Assert.Empty(await connection.QueryAsync("PRAGMA foreign_key_check"));
        }
        finally
        {
            DeleteDatabase(path);
        }
    }

    private static async Task<(
        string Path,
        DocumentManagementRepository Repository,
        IDatabaseConnectionFactory Factory,
        MemoryObjectStorage Storage,
        DocumentActorContext Actor)> CreateRepositoryAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), $"klop-core-documents-{Guid.NewGuid():N}.db");
        var options = new DatabaseProviderOptions(
            DatabaseProvider.Sqlite,
            $"Data Source={path};Foreign Keys=True;Pooling=False");
        var factory = new CoreDatabaseConnectionFactory(options);
        await new SqliteDatabaseInitializer(options, factory).InitializeAsync(default);
        var storage = new MemoryObjectStorage();
        var repository = new DocumentManagementRepository(
            factory,
            new CoreUnitOfWork(factory),
            storage,
            options);
        var actor = new DocumentActorContext(
            "tenant-test",
            "actor-test",
            "68c4fe11-49aa-4ba2-9000-000000000001",
            "correlation-test",
            "TENANT");
        return (path, repository, factory, storage, actor);
    }

    private static DocumentUploadInput CreateInput(byte[] content, string hash) => new(
        1,
        "INVOICE",
        "invoice.pdf",
        hash,
        content.Length,
        "application/pdf",
        new MemoryStream(content, writable: false),
        null);

    private static void DeleteDatabase(string path)
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            if (File.Exists(path + suffix))
            {
                File.Delete(path + suffix);
            }
        }
    }

    private sealed class MemoryObjectStorage : IObjectStorage
    {
        private readonly Dictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

        public int StoredCount => _objects.Count;

        public string CreatePrivateReference(string tenantReference, string documentId, string documentVersionId) =>
            $"{tenantReference}/{documentId}/{documentVersionId}";

        public async Task PutAsync(
            string privateReference,
            Stream content,
            long contentLength,
            string sha256,
            CancellationToken cancellationToken)
        {
            using var memory = new MemoryStream();
            await content.CopyToAsync(memory, cancellationToken);
            var bytes = memory.ToArray();
            Assert.Equal(contentLength, bytes.Length);
            Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
            _objects[privateReference] = bytes;
        }

        public Task<Stream?> OpenReadAsync(string privateReference, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(_objects.TryGetValue(privateReference, out var bytes)
                ? new MemoryStream(bytes, writable: false)
                : null);

        public Task DeleteAsync(string privateReference, CancellationToken cancellationToken)
        {
            _objects.Remove(privateReference);
            return Task.CompletedTask;
        }
    }
}
