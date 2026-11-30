using System.Data;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Features.Configuration;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Infrastructure.Configuration;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class ConfigurationRepository(
    IDatabaseConnectionFactory connectionFactory,
    DatabaseProviderOptions providerOptions,
    SqliteNamedQueryCatalog queryCatalog) : IConfigurationRepository
{
    public async Task<IReadOnlyCollection<ConfigurationMetadata>> GetMetadataAsync(
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        var isSqlite = providerOptions.Provider == DatabaseProvider.Sqlite;
        var command = new CommandDefinition(
            isSqlite ? queryCatalog.Get("cfg_Configuration_GetByKey.sql") : "cfg.usp_Configuration_GetCatalog",
            commandType: isSqlite ? CommandType.Text : CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        var rows = await connection.QueryAsync<ConfigurationMetadataRow>(command);
        return rows.Select(row => new ConfigurationMetadata(
            row.Key,
            row.Category,
            row.ValueType,
            row.Sensitive != 0,
            row.Editable != 0,
            row.RequiresRestart != 0,
            checked((int)row.Version))).ToArray();
    }

    private sealed class ConfigurationMetadataRow
    {
        public required string Key { get; init; }
        public required string Category { get; init; }
        public required string ValueType { get; init; }
        public long Sensitive { get; init; }
        public long Editable { get; init; }
        public long RequiresRestart { get; init; }
        public long Version { get; init; }
    }
}
