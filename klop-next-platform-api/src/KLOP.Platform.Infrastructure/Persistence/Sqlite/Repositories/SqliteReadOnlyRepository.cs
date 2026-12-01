using Dapper;
using KLOP.Platform.Domain;

namespace KLOP.Platform.Infrastructure;

public sealed class SqliteReadOnlyRepository(
    SqliteConnectionFactory factory,
    RuntimeSettings settings,
    IRuntimeConfigurationReader configurationReader)
{
    public async Task<IReadOnlyList<OrganizationType>> OrganizationTypes(CancellationToken cancellationToken)
    {
        using var connection = factory.Open();
        var rows = await connection.QueryAsync<OrganizationType>(new CommandDefinition(
            """
            SELECT OrganizationTypeId, Code, Name, CountryCode
            FROM mst__OrganizationTypes
            WHERE IsActive = 1
            ORDER BY SortOrder, Code
            """,
            commandTimeout: settings.CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<TenantType>> TenantTypes(CancellationToken cancellationToken)
    {
        using var connection = factory.Open();
        var rows = await connection.QueryAsync<TenantType>(new CommandDefinition(
            """
            SELECT Code, Name, AllowMultipleMembers, IsActive
            FROM mst__TenantTypes
            WHERE IsActive = 1
            ORDER BY SortOrder, Code
            """,
            commandTimeout: settings.CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
        return rows.AsList();
    }

    public Task<ConfigurationEntry?> GetConfiguration(string key, CancellationToken cancellationToken) =>
        configurationReader.GetConfiguration(key, cancellationToken);

    public async Task CheckDatabase(CancellationToken cancellationToken)
    {
        using var connection = factory.Open();
        var integrity = await connection.ExecuteScalarAsync<string>(new CommandDefinition(
            "PRAGMA quick_check", commandTimeout: settings.CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
        if (integrity != "ok")
            throw new InvalidOperationException("The SQLite runtime database is not ready.");
        var currentSettings = await RuntimeSettings.Load(configurationReader,
            settings.DevelopmentTermsBypassEnabled, cancellationToken);
        if (currentSettings != settings)
            throw new InvalidOperationException("The SQLite runtime configuration changed after startup.");
    }
}
