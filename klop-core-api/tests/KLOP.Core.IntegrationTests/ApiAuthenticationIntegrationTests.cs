using System.Net;
using System.Data.Common;
using System.Text.Json;
using Dapper;
using KLOP.Core.Application.Abstractions.Security;
using KLOP.Core.Application.Features.Identity;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using KLOP.Core.Infrastructure.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KLOP.Core.IntegrationTests;

public sealed class ApiAuthenticationIntegrationTests
{
    [Fact]
    public async Task MissingAndInvalidKeysReturnUnauthorized()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();

        var missing = await client.GetAsync("/api/v1/system/health");
        using var invalidRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/system/health");
        invalidRequest.Headers.Add("X-API-Key", "invalid-test-key");
        var invalid = await client.SendAsync(invalidRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task FailedAuthenticationDoesNotPersistOrReturnThePresentedSecret()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();
        const string presentedSecret = "raw-api-key-value-that-must-not-be-logged";
        using var response = await SendWithKeyAsync(
            client,
            "/api/v1/system/health",
            presentedSecret);
        var body = await response.Content.ReadAsStringAsync();
        var recordedEvents = JsonSerializer.Serialize(factory.SecurityEvents);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain(presentedSecret, body, StringComparison.Ordinal);
        Assert.DoesNotContain(presentedSecret, recordedEvents, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailedAuthenticationDoesNotPersistMalformedKeyIdentifier()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();
        var presentedKey = $"kcp_{new string('z', 32)}_{new string('a', 43)}";
        using var response = await SendWithKeyAsync(
            client,
            "/api/v1/system/health",
            presentedKey);

        var recordedEvent = Assert.Single(factory.SecurityEvents);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(recordedEvent.KeyIdentifier);
        Assert.DoesNotContain(presentedKey, JsonSerializer.Serialize(recordedEvent), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CredentialStoreFailureReturnsServiceUnavailableWithoutLeakingDetails()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();
        using var response = await SendWithKeyAsync(
            client,
            "/api/v1/system/health",
            CoreApiFactory.DatabaseUnavailableKey);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("connection", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stack", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ApplicationAndAdminKeysReturnOnlySafeServiceAccountMetadata()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();

        using var applicationResponse = await SendWithKeyAsync(
            client,
            "/api/v1/service-accounts/me",
            CoreApiFactory.ApplicationKey);
        using var adminResponse = await SendWithKeyAsync(
            client,
            "/api/v1/service-accounts/me",
            CoreApiFactory.AdminKey);
        var applicationJson = await applicationResponse.Content.ReadAsStringAsync();
        var adminJson = await adminResponse.Content.ReadAsStringAsync();
        using var applicationAccount = JsonDocument.Parse(applicationJson);
        using var adminAccount = JsonDocument.Parse(adminJson);

        Assert.Equal(HttpStatusCode.OK, applicationResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);
        Assert.Equal(
            "KLOP_PLATFORM_APP",
            applicationAccount.RootElement.GetProperty("code").GetString());
        Assert.Equal("APPLICATION", applicationAccount.RootElement.GetProperty("accountType").GetString());
        Assert.Equal("ADMIN", adminAccount.RootElement.GetProperty("accountType").GetString());
        Assert.DoesNotContain("KeyHash", applicationJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("KeyHash", adminJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DatabaseBackedPermissionPolicyDeniesUnmappedPermission()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();
        using var response = await SendWithKeyAsync(
            client,
            "/api/v1/configurations",
            CoreApiFactory.ReadOnlyKey);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(factory.SecurityEvents, securityEvent => securityEvent.EventCode == "authorization.denied");
    }

    [Fact]
    public async Task DocumentRoutesRequirePermissionAndVerifiedPlatformTenantContext()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();
        using var denied = await SendWithKeyAsync(
            client,
            "/api/v1/document-types",
            CoreApiFactory.ReadOnlyKey);
        using var missingIdentity = await SendWithKeyAsync(
            client,
            "/api/v1/document-types",
            CoreApiFactory.DocumentReadKey);
        var error = await missingIdentity.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, missingIdentity.StatusCode);
        Assert.Contains("verified-platform-identity-required", error, StringComparison.Ordinal);
        Assert.DoesNotContain("tenantReference", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HealthReadinessVersionAndSafeConfigurationMetadataRequireAuthentication()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();

        using var health = await SendWithKeyAsync(client, "/api/v1/system/health", CoreApiFactory.ApplicationKey);
        using var readiness = await SendWithKeyAsync(client, "/api/v1/system/readiness", CoreApiFactory.ApplicationKey);
        using var version = await SendWithKeyAsync(client, "/api/v1/system/version", CoreApiFactory.ApplicationKey);
        using var configurations = await SendWithKeyAsync(client, "/api/v1/configurations", CoreApiFactory.ApplicationKey);
        var configurationJson = await configurations.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, readiness.StatusCode);
        Assert.Equal(HttpStatusCode.OK, version.StatusCode);
        Assert.Equal(HttpStatusCode.OK, configurations.StatusCode);
        Assert.DoesNotContain("ConfigurationValue", configurationJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DefaultValue", configurationJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DevelopmentOpenApiIsProtectedAndDocumentsApiKeyScheme()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();

        var unauthenticated = await client.GetAsync("/swagger/v1/swagger.json");
        using var authenticated = await SendWithKeyAsync(
            client,
            "/swagger/v1/swagger.json",
            CoreApiFactory.ApplicationKey);
        var openApi = await authenticated.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);
        Assert.Contains("X-API-Key", openApi, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevelopmentRequestLoggingPersistsSafeRouteMetadataOnly()
    {
        using var factory = new CoreApiFactory();
        using var client = factory.CreateClient();
        const string querySecret = "synthetic-query-secret-must-not-be-logged";
        const string correlationSecret = "synthetic-correlation-secret-must-not-be-logged";
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/system/health?api_key={querySecret}");
        request.Headers.Add("X-API-Key", CoreApiFactory.ApplicationKey);
        request.Headers.Add("X-Correlation-ID", correlationSecret);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var connection = new SqliteConnection(
            $"Data Source={factory.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        string? storedLog = null;
        for (var attempt = 0; attempt < 50 && storedLog is null; attempt++)
        {
            storedLog = await connection.QuerySingleOrDefaultAsync<string>(
                """
                SELECT RouteTemplate || '|' || SanitizedPropertiesJson || '|' ||
                       COALESCE(CorrelationId, '') || '|' || COALESCE(SanitizedException, '')
                FROM log_ApplicationLogs
                WHERE RouteTemplate = '/api/v1/system/health'
                ORDER BY OccurredAtUtc DESC
                LIMIT 1
                """);
            if (storedLog is null)
            {
                await Task.Delay(20);
            }
        }

        Assert.NotNull(storedLog);
        Assert.DoesNotContain(querySecret, storedLog, StringComparison.Ordinal);
        Assert.DoesNotContain(correlationSecret, storedLog, StringComparison.Ordinal);
        Assert.DoesNotContain(CoreApiFactory.ApplicationKey, storedLog, StringComparison.Ordinal);
        Assert.DoesNotContain("api_key", storedLog, StringComparison.OrdinalIgnoreCase);
    }

    private static Task<HttpResponseMessage> SendWithKeyAsync(
        HttpClient client,
        string path,
        string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-API-Key", key);
        return client.SendAsync(request);
    }

    private sealed class CoreApiFactory : WebApplicationFactory<Program>
    {
        public const string ApplicationKey = "synthetic-application-key";
        public const string AdminKey = "synthetic-admin-key";
        public const string ReadOnlyKey = "synthetic-read-only-key";
        public const string DatabaseUnavailableKey = "synthetic-database-unavailable-key";
        public const string DocumentReadKey = "synthetic-document-read-key";

        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"klop-core-api-{Guid.NewGuid():N}.db");
        private readonly RecordingSecurityEventWriter _securityEventWriter = new();
        public IReadOnlyCollection<SecurityEvent> SecurityEvents => _securityEventWriter.Events;
        public string DatabasePath => _databasePath;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["KlopCore:Database:Provider"] = "Sqlite",
                    ["ConnectionStrings:KlopCoreSqlite"] =
                        $"Data Source={_databasePath};Foreign Keys=True;Pooling=False"
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DatabaseProviderOptions>();
                services.AddSingleton(new DatabaseProviderOptions(
                    DatabaseProvider.Sqlite,
                    $"Data Source={_databasePath};Foreign Keys=True;Pooling=False"));
                services.RemoveAll<IApiKeyAuthenticator>();
                services.AddSingleton<IApiKeyAuthenticator, FakeApiKeyAuthenticator>();
                services.RemoveAll<ISecurityEventWriter>();
                services.AddSingleton<ISecurityEventWriter>(_securityEventWriter);
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
            {
                var path = _databasePath + suffix;
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        private sealed class FakeApiKeyAuthenticator : IApiKeyAuthenticator
        {
            public Task<AuthenticatedServiceAccount?> AuthenticateAsync(
                string presentedKey,
                CancellationToken cancellationToken)
            {
                if (presentedKey == DatabaseUnavailableKey)
                {
                    throw new SimulatedDatabaseException();
                }

                AuthenticatedServiceAccount? account = presentedKey switch
                {
                    ApplicationKey => new AuthenticatedServiceAccount(
                        Guid.Parse("68c4fe11-49aa-4ba2-9000-000000000001"),
                        "KLOP_PLATFORM_APP",
                        "Synthetic Platform API",
                        "APPLICATION",
                        ["system.info.read", "configuration.read"]),
                    AdminKey => new AuthenticatedServiceAccount(
                        Guid.Parse("68c4fe11-49aa-4ba2-9000-000000000002"),
                        "KLOP_CORE_ADMIN",
                        "Synthetic CORE Admin",
                        "ADMIN",
                        ["system.info.read", "configuration.read"]),
                    ReadOnlyKey => new AuthenticatedServiceAccount(
                        Guid.Parse("68c4fe11-49aa-4ba2-9000-000000000001"),
                        "KLOP_PLATFORM_APP",
                        "Synthetic Platform API",
                        "APPLICATION",
                        ["system.info.read"]),
                    DocumentReadKey => new AuthenticatedServiceAccount(
                        Guid.Parse("68c4fe11-49aa-4ba2-9000-000000000001"),
                        "KLOP_PLATFORM_APP",
                        "Synthetic Platform API",
                        "APPLICATION",
                        ["document.read"]),
                    _ => null
                };
                return Task.FromResult(account);
            }
        }

        private sealed class RecordingSecurityEventWriter : ISecurityEventWriter
        {
            private readonly List<SecurityEvent> _events = [];
            public IReadOnlyCollection<SecurityEvent> Events => _events;

            public Task WriteAsync(SecurityEvent securityEvent, CancellationToken cancellationToken)
            {
                _events.Add(securityEvent);
                return Task.CompletedTask;
            }
        }

        private sealed class SimulatedDatabaseException() : DbException;
    }
}
