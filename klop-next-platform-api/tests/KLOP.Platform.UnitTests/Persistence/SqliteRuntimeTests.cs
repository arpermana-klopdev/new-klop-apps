using System.Security.Cryptography;
using KLOP.Platform.Application;
using KLOP.Platform.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KLOP.Platform.UnitTests.Persistence;

public sealed class SqliteRuntimeTests
{
    private static readonly (string Key, string? Value, string ValueType, string StorageType)[] Seed =
    [
        ("auth.access_token_minutes", "15", "INTEGER", "PLAIN"),
        ("auth.refresh_token_days", "7", "INTEGER", "PLAIN"),
        ("auth.email_verification_hours", "24", "INTEGER", "PLAIN"),
        ("security.max_login_attempts", "5", "INTEGER", "PLAIN"),
        ("security.password.min_length", "12", "INTEGER", "PLAIN"),
        ("security.auth_requests_per_minute", "10", "INTEGER", "PLAIN"),
        ("database.command_timeout_seconds", "5", "INTEGER", "PLAIN"),
        ("registration.personal.enabled", "false", "BOOLEAN", "PLAIN"),
        ("registration.organization.enabled", "false", "BOOLEAN", "PLAIN"),
        ("registration.legal_consent_enforcement", "true", "BOOLEAN", "PLAIN"),
        ("notification.email_verification_templates.enabled", "false", "BOOLEAN", "PLAIN"),
        ("notification.email_verification_delivery_audit.enabled", "false", "BOOLEAN", "PLAIN"),
        ("auth.jwt.issuer", "https://localhost:5001", "STRING", "PLAIN"),
        ("auth.jwt.audience", "klop-platform-development", "STRING", "PLAIN"),
        ("web.allowed_origin", "https://localhost:5173", "STRING", "PLAIN"),
        ("smtp.host", "disabled.invalid", "STRING", "PLAIN"),
        ("smtp.port", "2525", "INTEGER", "PLAIN"),
        ("smtp.from", "no-reply@example.invalid", "STRING", "PLAIN"),
        ("smtp.require_tls", "true", "BOOLEAN", "PLAIN"),
        ("smtp.username", null, "STRING", "PLAIN"),
        ("auth.signing_key_ref", null, "STRING", "KEYVAULT_REFERENCE"),
        ("smtp.password_ref", null, "STRING", "KEYVAULT_REFERENCE")
    ];

    [Fact]
    public void ProviderSelectionDefaultsToSqlServerAndRejectsUnknownOrProductionSqlite()
    {
        var defaults = new ConfigurationBuilder().Build();
        Assert.Equal(RuntimeDatabaseProvider.SqlServer,
            RuntimeDatabaseProviderSelection.Resolve(defaults, isDevelopment: false));

        var sqlite = Configuration("SQLite");
        Assert.Equal(RuntimeDatabaseProvider.SQLite,
            RuntimeDatabaseProviderSelection.Resolve(sqlite, isDevelopment: true));
        Assert.Throws<InvalidOperationException>(() =>
            RuntimeDatabaseProviderSelection.Resolve(Configuration("mystery"), isDevelopment: true));
        Assert.Throws<InvalidOperationException>(() =>
            RuntimeDatabaseProviderSelection.Resolve(sqlite, isDevelopment: false));
    }

    [Fact]
    public async Task SQLiteLoadsValidatedSettingsAndReadsOnlyActiveMasterCatalogs()
    {
        using var fixture = new RuntimeFixture();
        var factory = fixture.CreateFactory();
        var reader = new SqliteRuntimeConfigurationReader(factory);
        var settings = await RuntimeSettings.Load(reader);
        var repository = new SqliteReadOnlyRepository(factory, settings, reader,
            fixture.CreateRegistrationFactory());

        var organizationTypes = await repository.OrganizationTypes(CancellationToken.None);
        var tenantTypes = await repository.TenantTypes(CancellationToken.None);
        var configuration = await repository.GetConfiguration(
            "database.command_timeout_seconds", CancellationToken.None);
        await repository.CheckDatabase(CancellationToken.None);

        Assert.Equal(7, organizationTypes.Count);
        Assert.Equal(2, tenantTypes.Count);
        Assert.All(tenantTypes, tenantType => Assert.True(tenantType.IsActive));
        Assert.Equal("5", configuration?.ConfigurationValue);
        Assert.Equal("INTEGER", configuration?.ValueType);
        Assert.False(settings.PersonalRegistrationEnabled);
        Assert.False(settings.OrganizationRegistrationEnabled);
        Assert.True(settings.LegalConsentEnforcement);
        Assert.EndsWith(".invalid", settings.SmtpHost, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RuntimeSettingsAndRepeatedReadinessLeaveReaderLifetimeWithCaller()
    {
        using var fixture = new RuntimeFixture();
        var factory = fixture.CreateFactory();
        var reader = new TrackingRuntimeConfigurationReader(
            new SqliteRuntimeConfigurationReader(factory));

        var settings = await RuntimeSettings.Load(reader);
        var repository = new SqliteReadOnlyRepository(factory, settings, reader,
            fixture.CreateRegistrationFactory());
        await repository.CheckDatabase(CancellationToken.None);
        await repository.CheckDatabase(CancellationToken.None);

        Assert.Equal(0, reader.DisposeCount);
    }

    [Fact]
    public async Task SQLiteDependencyRegistrationUsesOnlySQLiteAndUnavailableEmailServices()
    {
        using var fixture = new RuntimeFixture();
        var configuration = new ConfigurationBuilder().Build();
        using var keyMaterial = new KeyMaterial(RSA.Create(3072), "sqlite-di-test");
        var services = new ServiceCollection();
        services.AddLogging();
        var factory = fixture.CreateFactory();
        services.AddSingleton<IRuntimeConfigurationReader>(
            new SqliteRuntimeConfigurationReader(factory));
        services.AddPlatformSqliteInfrastructure(
            factory, fixture.Settings, new KeyVaultSecrets(configuration), keyMaterial);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPlatformRepository>();

        Assert.IsType<SqliteUnavailableEmailSender>(provider.GetRequiredService<IVerificationEmailSender>());
        Assert.Null(provider.GetService<ISmtpMailTransport>());
        Assert.Null(provider.GetService<SqlConnectionFactory>());
        Assert.Equal(7, (await repository.OrganizationTypes(CancellationToken.None)).Count);
    }

    [Fact]
    public async Task UnsupportedRepositoryOperationsFailClosed()
    {
        using var fixture = new RuntimeFixture();
        var repository = SqliteRepositoryProxy.Create<IPlatformRepository>(
            new SqliteReadOnlyRepository(fixture.CreateFactory(), fixture.Settings,
                new SqliteRuntimeConfigurationReader(fixture.CreateFactory()),
                fixture.CreateRegistrationFactory()));

        var exception = await Assert.ThrowsAsync<TenantRegistrationDisabledException>(() =>
            repository.Register("dev@example.invalid", "Development", "hash", new byte[32], "request",
                Guid.NewGuid(), RegistrationTypeCodes.Personal, Guid.NewGuid(), true, false,
                CancellationToken.None));

        Assert.Equal("Tenant registration is disabled.", exception.Message);
    }

    [Fact]
    public async Task MissingRequiredActiveConfigurationFailsClosed()
    {
        using var fixture = new RuntimeFixture();
        fixture.Deactivate("auth.jwt.audience");
        var reader = new SqliteRuntimeConfigurationReader(fixture.CreateFactory());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RuntimeSettings.Load(reader));

        Assert.Contains("auth.jwt.audience", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidBoundedConfigurationFailsClosed()
    {
        using var fixture = new RuntimeFixture();
        fixture.SetConfigurationValue("auth.access_token_minutes", "1");
        var reader = new SqliteRuntimeConfigurationReader(fixture.CreateFactory());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RuntimeSettings.Load(reader));

        Assert.Contains("outside its allowed range", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SQLiteConnectionsEnableForeignKeysAndRemainReadOnly()
    {
        using var fixture = new RuntimeFixture();
        using var connection = fixture.CreateFactory().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys";

        Assert.Equal(1L, command.ExecuteScalar());
        command.CommandText = """
            UPDATE cfg__SystemConfigurations SET ConfigurationValue = '13'
            WHERE ConfigurationKey = 'database.command_timeout_seconds'
            """;
        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());

        var source = SqliteConnectionFactory.ResolveStudioSourcePath();
        Assert.Throws<InvalidOperationException>(() => new SqliteConnectionFactory(source, source));
    }

    [Fact]
    public void RuntimeSchemaEnforcesForeignKeys()
    {
        using var fixture = new RuntimeFixture();
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = fixture.RuntimePath,
            Mode = SqliteOpenMode.ReadWrite,
            ForeignKeys = true
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO cfg__ConfigurationChangeRequests
                (ConfigurationKey, ProposedInteger, ExpectedVersionNumber,
                 ExpectedTargetRowVersion, ExpectedPolicyRowVersion, ReasonCode, RequesterUserId)
            VALUES
                ('database.command_timeout_seconds', 5, 1, zeroblob(8), zeroblob(8),
                 'ROUTINE_MAINTENANCE', 1)
            """;

        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
    }

    [Fact]
    public void MissingRuntimeFileIsNotCreated()
    {
        using var fixture = new RuntimeFixture();
        var missingPath = Path.Combine(Path.GetDirectoryName(fixture.RuntimePath)!, "missing.db");

        Assert.Throws<InvalidOperationException>(() =>
            new SqliteConnectionFactory(missingPath, SqliteConnectionFactory.ResolveStudioSourcePath()));
        Assert.False(File.Exists(missingPath));
    }

    [Fact]
    public void MissingRuntimeSchemaFailsWithoutCreatingOrRevealingThePath()
    {
        using var fixture = new RuntimeFixture(provisioned: false);
        var factory = fixture.CreateFactory();

        var exception = Assert.Throws<InvalidOperationException>(() => factory.Open());

        Assert.Equal("The SQLite runtime database is unavailable or invalid.", exception.Message);
        Assert.True(File.Exists(fixture.RuntimePath));
    }

    private static IConfiguration Configuration(string provider) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider
        }).Build();

    private sealed class TrackingRuntimeConfigurationReader(IRuntimeConfigurationReader inner)
        : IRuntimeConfigurationReader
    {
        public int DisposeCount { get; private set; }

        public Task<KLOP.Platform.Domain.ConfigurationEntry?> GetConfiguration(
            string key, CancellationToken cancellationToken) =>
            inner.GetConfiguration(key, cancellationToken);

        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RuntimeFixture : IDisposable
    {
        private readonly string directory = Path.Combine(
            Path.GetTempPath(), $"klop-sqlite-{Guid.NewGuid():N}", "runtime");

        public RuntimeFixture(bool provisioned = true)
        {
            Directory.CreateDirectory(directory);
            RuntimePath = Path.Combine(directory, "KlopPlatform.db");
            File.Copy(SqliteConnectionFactory.ResolveStudioSourcePath(), RuntimePath);
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = RuntimePath,
                Mode = SqliteOpenMode.ReadWrite,
                ForeignKeys = true
            }.ToString());
            connection.Open();
            if (provisioned)
            {
                using var version = connection.CreateCommand();
                version.CommandText = "PRAGMA user_version = 120";
                version.ExecuteNonQuery();
                foreach (var (key, value, valueType, storageType) in Seed)
                {
                    using var setting = connection.CreateCommand();
                    setting.CommandText = """
                    UPDATE cfg__SystemConfigurations
                    SET ConfigurationValue = $value, IsActive = 1
                    WHERE ConfigurationKey = $key AND ValueType = $valueType AND StorageType = $storageType
                    """;
                    setting.Parameters.AddWithValue("$value", (object?)value ?? DBNull.Value);
                    setting.Parameters.AddWithValue("$key", key);
                    setting.Parameters.AddWithValue("$valueType", valueType);
                    setting.Parameters.AddWithValue("$storageType", storageType);
                    Assert.Equal(1, setting.ExecuteNonQuery());
                }
            }
        }

        public string RuntimePath { get; }

        public RuntimeSettings Settings => new(
            "https://localhost:5001", "klop-platform-development", "https://localhost:5173",
            15, 7, 5, 12, 24, 5, 10, "disabled.invalid", 2525,
            "no-reply@example.invalid", true, null, null, null,
            LegalConsentEnforcement: true, PersonalRegistrationEnabled: false,
            OrganizationRegistrationEnabled: false);

        public SqliteConnectionFactory CreateFactory() =>
            new(RuntimePath, SqliteConnectionFactory.ResolveStudioSourcePath());

        public SqliteRegistrationConnectionFactory CreateRegistrationFactory() =>
            new(CreateFactory(), RuntimeDatabaseProvider.SQLite, isDevelopment: true);

        public void Deactivate(string key)
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = RuntimePath,
                Mode = SqliteOpenMode.ReadWrite,
                ForeignKeys = true
            }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE cfg__SystemConfigurations SET IsActive = 0
                WHERE ConfigurationKey = $key
                """;
            command.Parameters.AddWithValue("$key", key);
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        public void SetConfigurationValue(string key, string value)
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = RuntimePath,
                Mode = SqliteOpenMode.ReadWrite,
                ForeignKeys = true
            }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE cfg__SystemConfigurations SET ConfigurationValue = $value
                WHERE ConfigurationKey = $key
                """;
            command.Parameters.AddWithValue("$value", value);
            command.Parameters.AddWithValue("$key", key);
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        public void Dispose()
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
