using System.Data;
using System.Reflection;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Features.Identity;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using KLOP.Core.Infrastructure.Configuration;
using KLOP.Core.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace KLOP.Core.IntegrationTests;

public sealed class SqliteFoundationTests
{
    [Fact]
    public async Task InitializesIndependentSchemaWithForeignKeysAndNoCredentials()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await initializer.InitializeAsync(default);

            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync();
            Assert.Equal(1, await connection.ExecuteScalarAsync<int>("PRAGMA foreign_keys"));
            Assert.Equal("ok", await connection.ExecuteScalarAsync<string>("PRAGMA integrity_check"));
            Assert.Equal(2, await connection.ExecuteScalarAsync<int>("PRAGMA user_version"));
            Assert.Equal(28, await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'"));
            Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM iam_ApiKeys"));
            Assert.Equal(
                ["Development", "Production"],
                (await connection.QueryAsync<string>(
                    "SELECT EnvironmentCode FROM mst_Environments ORDER BY EnvironmentCode")).ToArray());
            Assert.Empty(await connection.QueryAsync("PRAGMA foreign_key_check"));
            Assert.Equal(10, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM mst_DocumentTypes"));

            await using var invalidAccountInsert = connection.CreateCommand();
            invalidAccountInsert.CommandText = """
                INSERT INTO iam_ServiceAccounts
                    (ServiceAccountId, AccountCode, DisplayName, ServiceAccountTypeCode, StatusCode, CreatedAtUtc)
                VALUES ('id', 'bad', 'bad', 'missing-type', 'Active', '2026-01-01T00:00:00Z')
                """;
            await Assert.ThrowsAsync<SqliteException>(
                () => invalidAccountInsert.ExecuteNonQueryAsync());
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task UpgradesV1DatabaseAndRerunsVersionedSeedsIdempotently()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await using (var connection = connectionFactory.CreateConnection())
            {
                await connection.OpenAsync();
                foreach (var resourceName in typeof(SqliteDatabaseInitializer).Assembly.GetManifestResourceNames()
                             .Where(name => name.EndsWith(
                                 "Schema.001_foundation.sql",
                                 StringComparison.Ordinal)
                                 || name.EndsWith("Seeds.001_foundation.sql", StringComparison.Ordinal))
                             .Order(StringComparer.Ordinal))
                {
                    await using var stream = typeof(SqliteDatabaseInitializer).Assembly
                        .GetManifestResourceStream(resourceName)!;
                    using var reader = new StreamReader(stream);
                    await connection.ExecuteAsync(await reader.ReadToEndAsync());
                }

                Assert.Equal(1, await connection.ExecuteScalarAsync<int>("PRAGMA user_version"));
            }

            await initializer.InitializeAsync(default);
            await initializer.InitializeAsync(default);

            await using var migrated = connectionFactory.CreateConnection();
            await migrated.OpenAsync();
            Assert.Equal(2, await migrated.ExecuteScalarAsync<int>("PRAGMA user_version"));
            Assert.Equal(10, await migrated.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM mst_DocumentTypes"));
            Assert.Equal(6, await migrated.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM iam_Permissions WHERE PermissionCode LIKE 'document.%'"));
            Assert.Equal(28, await migrated.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'"));
            Assert.Empty(await migrated.QueryAsync("PRAGMA foreign_key_check"));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task ConcurrentInitializationIsSafeAndLeavesSchemaAtLatestVersion()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await Task.WhenAll(initializer.InitializeAsync(default), initializer.InitializeAsync(default));

            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync();
            Assert.Equal(2, await connection.ExecuteScalarAsync<int>("PRAGMA user_version"));
            Assert.Empty(await connection.QueryAsync("PRAGMA foreign_key_check"));
            Assert.Equal(10, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM mst_DocumentTypes"));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task NamedQueryParameterTreatsIdentifierAsData()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await initializer.InitializeAsync(default);
            var repository = new IdentityRepository(
                connectionFactory,
                new DatabaseProviderOptions(DatabaseProvider.Sqlite, $"Data Source={databasePath}"),
                new SqliteNamedQueryCatalog());

            var result = await repository.GetApiKeyByIdentifierAsync("' OR 1=1 --", default);

            Assert.Null(result);
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task DatabaseBackedAuthenticationResolvesApplicationAndAdminPermissions()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await initializer.InitializeAsync(default);
            var queryCatalog = new SqliteNamedQueryCatalog();
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync();

            var applicationKey = await ProvisionSyntheticKeyAsync(
                connection,
                queryCatalog,
                "KLOP_PLATFORM_APP");
            var adminKey = await ProvisionSyntheticKeyAsync(
                connection,
                queryCatalog,
                "KLOP_CORE_ADMIN");
            var authenticator = new ApiKeyAuthenticator(new IdentityRepository(
                connectionFactory,
                new DatabaseProviderOptions(DatabaseProvider.Sqlite, $"Data Source={databasePath};Pooling=False"),
                queryCatalog));

            var application = await authenticator.AuthenticateAsync(applicationKey, default);
            var admin = await authenticator.AuthenticateAsync(adminKey, default);

            Assert.NotNull(application);
            Assert.NotNull(admin);
            Assert.Equal("APPLICATION", application.AccountType);
            Assert.Equal("ADMIN", admin.AccountType);
            Assert.Contains("system.info.read", application.Permissions);
            Assert.DoesNotContain("configuration.manage", application.Permissions);
            Assert.Contains("configuration.manage", admin.Permissions);
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task SecurityEventsPersistWithoutCredentialValuesAndCannotBeUpdated()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await initializer.InitializeAsync(default);
            var options = new DatabaseProviderOptions(
                DatabaseProvider.Sqlite,
                $"Data Source={databasePath};Foreign Keys=True;Pooling=False");
            var securityEvent = new SecurityEvent(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                "authentication.failed",
                "failure",
                null,
                "safe-public-key-id",
                "correlation-id",
                "request-id");
            var writer = new SecurityEventWriter(
                connectionFactory,
                options,
                new SqliteNamedQueryCatalog());

            await writer.WriteAsync(securityEvent, default);

            await using var connection = connectionFactory.CreateConnection();
            var savedIdentifier = await connection.ExecuteScalarAsync<string>(
                "SELECT KeyIdentifier FROM log_SecurityEvents WHERE SecurityEventId = @Id",
                new { Id = securityEvent.SecurityEventId.ToString("D") });
            Assert.Equal("safe-public-key-id", savedIdentifier);
            await Assert.ThrowsAsync<SqliteException>(() => connection.ExecuteAsync(
                "UPDATE log_SecurityEvents SET EventCode = 'changed' WHERE SecurityEventId = @Id",
                new { Id = securityEvent.SecurityEventId.ToString("D") }));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task ApplicationLogRepositoryWritesOnlyTheAllowlistedOperationalRecord()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await initializer.InitializeAsync(default);
            var options = new DatabaseProviderOptions(
                DatabaseProvider.Sqlite,
                $"Data Source={databasePath};Foreign Keys=True;Pooling=False");
            var logEntry = new ApplicationLogEntry(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                "Information",
                "KLOP.Core.Api",
                "Development",
                "KLOP.Core.Api.Middleware.OperationalRequestLoggingMiddleware",
                "http.request.completed",
                "HTTP request completed",
                """{"httpMethod":"GET","routeTemplate":"/api/v1/system/health","httpStatusCode":200,"durationMilliseconds":1}""",
                null,
                null,
                null,
                Guid.Parse("68c4fe11-49aa-4ba2-9000-000000000001"),
                null,
                "GET",
                "/api/v1/system/health",
                200,
                1,
                null);
            var repository = new ApplicationLogRepository(
                connectionFactory,
                options,
                new SqliteNamedQueryCatalog());

            await repository.InsertAsync(logEntry, default);

            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync();
            var saved = await connection.QuerySingleAsync(
                """
                SELECT LogLevelCode, ApplicationName, EnvironmentCode, EventCode, MessageTemplate,
                       RouteTemplate, HttpStatusCode, SanitizedException
                FROM log_ApplicationLogs
                WHERE LogId = @LogId
                """,
                new { LogId = logEntry.LogId.ToString("D") });
            Assert.Equal("Information", (string)saved.LogLevelCode);
            Assert.Equal("KLOP.Core.Api", (string)saved.ApplicationName);
            Assert.Equal("Development", (string)saved.EnvironmentCode);
            Assert.Equal("http.request.completed", (string)saved.EventCode);
            Assert.Equal("/api/v1/system/health", (string)saved.RouteTemplate);
            Assert.Equal(200, (int)saved.HttpStatusCode);
            Assert.Null((string?)saved.SanitizedException);
            Assert.Empty(await connection.QueryAsync("PRAGMA foreign_key_check"));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task AuditInsertCommitsAndRollsBackWithItsUnitOfWork()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await initializer.InitializeAsync(default);
            var unitOfWork = new CoreUnitOfWork(connectionFactory);
            var auditRepository = new AuditRepository(
                new DatabaseProviderOptions(DatabaseProvider.Sqlite, $"Data Source={databasePath}"),
                new SqliteNamedQueryCatalog());
            var committedEvent = CreateAuditEvent();

            await using (var transaction = await unitOfWork.BeginAsync(default))
            {
                await auditRepository.InsertAsync(committedEvent, transaction, default);
                await transaction.CommitAsync(default);
            }

            await using (var transaction = await unitOfWork.BeginAsync(default))
            {
                await auditRepository.InsertAsync(CreateAuditEvent(), transaction, default);
                await transaction.RollbackAsync(default);
            }

            await using var connection = connectionFactory.CreateConnection();
            var committedCount = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM aud_AuditEvents WHERE AuditEventId = @AuditEventId",
                new { AuditEventId = committedEvent.AuditEventId.ToString("D") });
            var totalCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM aud_AuditEvents");
            Assert.Equal(1, committedCount);
            Assert.Equal(1, totalCount);
            await Assert.ThrowsAsync<SqliteException>(() => connection.ExecuteAsync(
                "UPDATE aud_AuditEvents SET Outcome = 'changed' WHERE AuditEventId = @AuditEventId",
                new { AuditEventId = committedEvent.AuditEventId.ToString("D") }));
            await Assert.ThrowsAsync<SqliteException>(() => connection.ExecuteAsync(
                "DELETE FROM aud_AuditEvents WHERE AuditEventId = @AuditEventId",
                new { AuditEventId = committedEvent.AuditEventId.ToString("D") }));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task ConfigurationCatalogDoesNotExposeStoredValues()
    {
        var databasePath = CreateTemporaryPath();
        try
        {
            var (connectionFactory, initializer) = CreateInfrastructure(databasePath);
            await initializer.InitializeAsync(default);
            var repository = new ConfigurationRepository(
                connectionFactory,
                new DatabaseProviderOptions(DatabaseProvider.Sqlite, $"Data Source={databasePath}"),
                new SqliteNamedQueryCatalog());

            var configurations = await repository.GetMetadataAsync(default);

            Assert.Contains(configurations, configuration => configuration.Key == "logging.minimum-level");
            Assert.DoesNotContain(
                typeof(KLOP.Core.Application.Features.Configuration.ConfigurationMetadata).GetProperties(),
                property => property.Name is "Value" or "ConfigurationValue" or "DefaultValue");
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    private static (IDatabaseConnectionFactory Factory, IDatabaseInitializer Initializer)
        CreateInfrastructure(string databasePath)
    {
        var connectionString = $"Data Source={databasePath};Foreign Keys=True;Pooling=False";
        var options = new DatabaseProviderOptions(DatabaseProvider.Sqlite, connectionString);
        var factory = new CoreDatabaseConnectionFactory(options);
        return (factory, new SqliteDatabaseInitializer(options, factory));
    }

    private static AuditEvent CreateAuditEvent() => new(
        Guid.NewGuid(),
        DateTimeOffset.UtcNow,
        Guid.Parse("68c4fe11-49aa-4ba2-9000-000000000001"),
        "foundation.test",
        "SyntheticRecord",
        Guid.NewGuid().ToString("N"),
        "success",
        Guid.NewGuid().ToString("N"),
        null,
        null,
        """{"safe":true}""");

    private static async Task<string> ProvisionSyntheticKeyAsync(
        System.Data.Common.DbConnection connection,
        SqliteNamedQueryCatalog queryCatalog,
        string accountCode)
    {
        var accountId = await connection.QuerySingleAsync<string>(
            queryCatalog.Get("iam_ServiceAccount_GetActiveByCode.sql"),
            new { AccountCode = accountCode });
        var keyIdentifier = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))
            .ToLowerInvariant();
        var secret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var hash = System.Security.Cryptography.SHA256.HashData(secret);
        var key = $"kcp_{keyIdentifier}_{Convert.ToBase64String(secret).TrimEnd('=').Replace('+', '-').Replace('/', '_')}";
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(secret);
        var now = DateTimeOffset.UtcNow;
        await connection.ExecuteAsync(queryCatalog.Get("iam_ApiKey_Provision.sql"), new
        {
            ApiKeyId = Guid.NewGuid().ToString("D"),
            ServiceAccountId = accountId,
            KeyIdentifier = keyIdentifier,
            KeyHash = hash,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(10),
            Description = "Synthetic integration-test credential"
        });
        return key;
    }

    private static string CreateTemporaryPath() =>
        Path.Combine(Path.GetTempPath(), $"klop-core-api-{Guid.NewGuid():N}.db");

    private static void DeleteTemporaryDatabase(string databasePath)
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var path = databasePath + suffix;
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
