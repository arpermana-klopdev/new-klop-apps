using System.Text.Json;
using Dapper;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed partial class DocumentManagementRepository
{
    public async Task<IReadOnlyCollection<DocumentConfigurationVersion>> GetConfigurationHistoryAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        CancellationToken cancellationToken)
    {
        EnsureConfigurationScope(actor, scopeCode, configTypeCode);
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var rows = await connection.QueryAsync<ConfigurationVersionRow>(new CommandDefinition(
            ConfigurationSelect + """
             WHERE ScopeCode = @ScopeCode
               AND ((@ScopeCode = 'PLATFORM' AND TenantReference IS NULL)
                    OR (@ScopeCode = 'TENANT' AND TenantReference = @TenantReference))
               AND ConfigTypeCode = @ConfigTypeCode
               AND ConfigKey = @ConfigKey
             ORDER BY VersionNumber DESC
            """,
            new
            {
                ScopeCode = scopeCode,
                actor.TenantReference,
                ConfigTypeCode = configTypeCode,
                ConfigKey = configKey
            },
            cancellationToken: cancellationToken));
        return rows.Select(ToConfiguration).ToArray();
    }

    public async Task<DocumentConfigurationVersion?> GetConfigurationVersionAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        int? versionNumber,
        CancellationToken cancellationToken)
    {
        EnsureConfigurationScope(actor, scopeCode, configTypeCode);
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var sql = ConfigurationSelect + """
             WHERE ScopeCode = @ScopeCode
               AND ((@ScopeCode = 'PLATFORM' AND TenantReference IS NULL)
                    OR (@ScopeCode = 'TENANT' AND TenantReference = @TenantReference))
               AND ConfigTypeCode = @ConfigTypeCode
               AND ConfigKey = @ConfigKey
            """;
        if (versionNumber is { } version)
        {
            sql += " AND VersionNumber = @VersionNumber";
        }
        else
        {
            sql += " AND StatusCode = 'PUBLISHED' ORDER BY VersionNumber DESC LIMIT 1";
        }

        var row = await connection.QueryFirstOrDefaultAsync<ConfigurationVersionRow>(new CommandDefinition(
            sql,
            new
            {
                ScopeCode = scopeCode,
                actor.TenantReference,
                ConfigTypeCode = configTypeCode,
                ConfigKey = configKey,
                VersionNumber = versionNumber
            },
            cancellationToken: cancellationToken));
        return row is null ? null : ToConfiguration(row);
    }

    public async Task<DocumentConfigurationVersion?> SaveConfigurationDraftAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        string configurationJson,
        int? expectedDraftVersion,
        CancellationToken cancellationToken)
    {
        EnsureConfigurationScope(actor, scopeCode, configTypeCode);
        EnsureSqlite();
        var validation = DocumentConfigurationValidator.Validate(configTypeCode, configKey, configurationJson);
        if (!validation.IsValid)
        {
            throw new DocumentRequestException(422, "invalid-document-configuration", "Configuration validation failed.");
        }

        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var latest = await transaction.Connection.QuerySingleOrDefaultAsync<ConfigurationStateRow>(
            new CommandDefinition(
                """
                SELECT ConfigVersionId, VersionNumber, StatusCode
                FROM cfg_DocumentManagementConfigVersions
                WHERE ScopeCode = @ScopeCode
                  AND ((@ScopeCode = 'PLATFORM' AND TenantReference IS NULL)
                       OR (@ScopeCode = 'TENANT' AND TenantReference = @TenantReference))
                  AND ConfigTypeCode = @ConfigTypeCode
                  AND ConfigKey = @ConfigKey
                ORDER BY VersionNumber DESC
                LIMIT 1
                """,
                new
                {
                    ScopeCode = scopeCode,
                    actor.TenantReference,
                    ConfigTypeCode = configTypeCode,
                    ConfigKey = configKey
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));

        if ((latest?.StatusCode == "DRAFT" && expectedDraftVersion != latest.VersionNumber)
            || (latest?.StatusCode != "DRAFT" && expectedDraftVersion is not null))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new DocumentRequestException(
                409,
                "configuration-version-conflict",
                "The draft configuration has changed.");
        }

        var newVersion = (latest?.VersionNumber ?? 0) + 1;
        var versionId = Guid.NewGuid().ToString("N");
        var now = UtcNow();
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO cfg_DocumentManagementConfigVersions
                (ConfigVersionId, ScopeCode, TenantReference, ConfigTypeCode, ConfigKey,
                 VersionNumber, StatusCode, ConfigurationJson, CreatedByActorReference, CreatedAtUtc)
            VALUES
                (@VersionId, @ScopeCode, @TenantReference, @ConfigTypeCode, @ConfigKey,
                 @VersionNumber, 'DRAFT', @ConfigurationJson, @ActorReference, @Now)
            """,
            new
            {
                VersionId = versionId,
                ScopeCode = scopeCode,
                actor.TenantReference,
                ConfigTypeCode = configTypeCode,
                ConfigKey = configKey,
                VersionNumber = newVersion,
                ConfigurationJson = configurationJson,
                actor.ActorReference,
                Now = now
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            "document.configuration.draft-saved",
            "DocumentConfiguration",
            versionId,
            "success",
            configTypeCode,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetConfigurationVersionAsync(
            actor,
            scopeCode,
            configTypeCode,
            configKey,
            checked((int)newVersion),
            cancellationToken);
    }

    public async Task<DocumentConfigurationVersion?> PublishConfigurationAsync(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode,
        string configKey,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        EnsureConfigurationScope(actor, scopeCode, configTypeCode);
        EnsureSqlite();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var draft = await transaction.Connection.QuerySingleOrDefaultAsync<ConfigurationVersionRow>(
            new CommandDefinition(
                ConfigurationSelect + """
                 WHERE ScopeCode = @ScopeCode
                   AND ((@ScopeCode = 'PLATFORM' AND TenantReference IS NULL)
                        OR (@ScopeCode = 'TENANT' AND TenantReference = @TenantReference))
                   AND ConfigTypeCode = @ConfigTypeCode
                   AND ConfigKey = @ConfigKey
                   AND VersionNumber = @VersionNumber
                   AND StatusCode = 'DRAFT'
                """,
                new
                {
                    ScopeCode = scopeCode,
                    actor.TenantReference,
                    ConfigTypeCode = configTypeCode,
                    ConfigKey = configKey,
                    VersionNumber = versionNumber
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));
        if (draft is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var validation = DocumentConfigurationValidator.Validate(
            configTypeCode,
            configKey,
            draft.ConfigurationJson);
        if (!validation.IsValid)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new DocumentRequestException(422, "invalid-document-configuration", "Configuration validation failed.");
        }

        if (configTypeCode == "MASTER_DATA")
        {
            await PublishDocumentTypesAsync(transaction, draft.ConfigurationJson, cancellationToken);
        }

        var now = UtcNow();
        await transaction.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE cfg_DocumentManagementConfigVersions
            SET StatusCode = 'PUBLISHED',
                PublishedByActorReference = @ActorReference,
                PublishedAtUtc = @Now,
                UpdatedByActorReference = @ActorReference,
                UpdatedAtUtc = @Now
            WHERE ConfigVersionId = @VersionId AND StatusCode = 'DRAFT'
            """,
            new
            {
                actor.ActorReference,
                Now = now,
                VersionId = draft.ConfigVersionId
            },
            transaction.Transaction,
            cancellationToken: cancellationToken));
        await WriteAuditAsync(
            transaction,
            actor,
            "document.configuration.published",
            "DocumentConfiguration",
            draft.ConfigVersionId,
            "success",
            configTypeCode,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetConfigurationVersionAsync(
            actor,
            scopeCode,
            configTypeCode,
            configKey,
            versionNumber,
            cancellationToken);
    }

    public async Task<DocumentConfigurationVersion?> GetEffectiveConfigurationAsync(
        string tenantReference,
        string configTypeCode,
        string configKey,
        CancellationToken cancellationToken)
    {
        EnsureSqlite();
        await using var connection = connectionFactory.CreateConnection();
        var row = await connection.QueryFirstOrDefaultAsync<ConfigurationVersionRow>(new CommandDefinition(
            ConfigurationSelect + """
             WHERE StatusCode = 'PUBLISHED'
               AND ConfigTypeCode = @ConfigTypeCode
               AND ConfigKey = @ConfigKey
               AND ((ScopeCode = 'TENANT' AND TenantReference = @TenantReference)
                    OR ScopeCode = 'PLATFORM')
             ORDER BY CASE ScopeCode WHEN 'TENANT' THEN 0 ELSE 1 END, VersionNumber DESC
             LIMIT 1
            """,
            new { TenantReference = tenantReference, ConfigTypeCode = configTypeCode, ConfigKey = configKey },
            cancellationToken: cancellationToken));
        return row is null ? null : ToConfiguration(row);
    }

    private static async Task PublishDocumentTypesAsync(
        KLOP.Core.Application.Abstractions.Persistence.IUnitOfWorkTransaction transaction,
        string configurationJson,
        CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(configurationJson);
        foreach (var item in document.RootElement.GetProperty("items").EnumerateArray())
        {
            await transaction.Connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE mst_DocumentTypes
                SET DisplayName = @DisplayName,
                    IsActive = @IsActive,
                    RowVersion = RowVersion + 1
                WHERE DocumentTypeCode = @Code
                """,
                new
                {
                    Code = item.GetProperty("code").GetString(),
                    DisplayName = item.GetProperty("displayName").GetString(),
                    IsActive = item.GetProperty("isActive").GetBoolean() ? 1 : 0
                },
                transaction.Transaction,
                cancellationToken: cancellationToken));
        }
    }

    private static void EnsureConfigurationScope(
        DocumentActorContext actor,
        string scopeCode,
        string configTypeCode)
    {
        if (scopeCode != actor.ScopeCode
            || (scopeCode == "TENANT" && string.IsNullOrWhiteSpace(actor.TenantReference))
            || scopeCode is not ("TENANT" or "PLATFORM")
            || (scopeCode == "TENANT" && configTypeCode == "MASTER_DATA"))
        {
            throw new DocumentRequestException(
                404,
                "document-configuration-not-found",
                "The configuration resource was not found.");
        }
    }

    private static DocumentConfigurationVersion ToConfiguration(ConfigurationVersionRow row) => new(
        row.ConfigVersionId,
        row.ScopeCode,
        row.TenantReference,
        row.ConfigTypeCode,
        row.ConfigKey,
        checked((int)row.VersionNumber),
        row.StatusCode,
        row.ConfigurationJson,
        DateTimeOffset.Parse(row.CreatedAtUtc),
        row.CreatedByActorReference,
        row.PublishedAtUtc is null ? null : DateTimeOffset.Parse(row.PublishedAtUtc),
        row.PublishedByActorReference);

    private const string ConfigurationSelect = """
        SELECT ConfigVersionId,
               ScopeCode,
               TenantReference,
               ConfigTypeCode,
               ConfigKey,
               VersionNumber,
               StatusCode,
               ConfigurationJson,
               CreatedAtUtc,
               CreatedByActorReference,
               PublishedAtUtc,
               PublishedByActorReference
        FROM cfg_DocumentManagementConfigVersions
        """;

    private sealed class ConfigurationVersionRow
    {
        public required string ConfigVersionId { get; init; }
        public required string ScopeCode { get; init; }
        public string? TenantReference { get; init; }
        public required string ConfigTypeCode { get; init; }
        public required string ConfigKey { get; init; }
        public long VersionNumber { get; init; }
        public required string StatusCode { get; init; }
        public required string ConfigurationJson { get; init; }
        public required string CreatedAtUtc { get; init; }
        public required string CreatedByActorReference { get; init; }
        public string? PublishedAtUtc { get; init; }
        public string? PublishedByActorReference { get; init; }
    }

    private sealed class ConfigurationStateRow
    {
        public required string ConfigVersionId { get; init; }
        public long VersionNumber { get; init; }
        public required string StatusCode { get; init; }
    }
}
