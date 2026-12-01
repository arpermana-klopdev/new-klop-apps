using System.Data;
using Dapper;
using KLOP.Platform.Domain;
using Microsoft.Data.Sqlite;

namespace KLOP.Platform.Infrastructure;

public interface IRuntimeConfigurationReader
    : IAsyncDisposable
{
    Task<ConfigurationEntry?> GetConfiguration(string key, CancellationToken cancellationToken);
}

public sealed class SqlServerRuntimeConfigurationReader : IRuntimeConfigurationReader
{
    private readonly Microsoft.Data.SqlClient.SqlConnection connection;

    public SqlServerRuntimeConfigurationReader(SqlConnectionFactory factory) =>
        connection = factory.Open();

    public async Task<ConfigurationEntry?> GetConfiguration(
        string key, CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        parameters.Add("ConfigurationKey", key, DbType.AnsiString, size: 150);
        return await connection.QuerySingleOrDefaultAsync<ConfigurationEntry>(new CommandDefinition(
            "cfg.usp_Configuration_GetByKey", parameters,
            commandType: CommandType.StoredProcedure, commandTimeout: 20,
            cancellationToken: cancellationToken));
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}

public sealed class SqliteRuntimeConfigurationReader : IRuntimeConfigurationReader
{
    private readonly SqliteConnectionFactory factory;

    public SqliteRuntimeConfigurationReader(SqliteConnectionFactory factory)
    {
        this.factory = factory;
        factory.ValidateIntegrity();
    }

    public async Task<ConfigurationEntry?> GetConfiguration(
        string key, CancellationToken cancellationToken)
    {
        try
        {
            using var connection = factory.Open();
            return await connection.QuerySingleOrDefaultAsync<ConfigurationEntry>(new CommandDefinition(
                """
                SELECT ConfigurationKey, ConfigurationValue, ValueType, StorageType
                FROM cfg__SystemConfigurations
                WHERE ConfigurationKey = @ConfigurationKey AND IsActive = 1
                """,
                new { ConfigurationKey = key }, commandTimeout: 5,
                cancellationToken: cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is SqliteException or InvalidOperationException)
        {
            throw new InvalidOperationException("The SQLite runtime configuration is unavailable.");
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
