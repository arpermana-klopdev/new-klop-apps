using System.Reflection;
using System.Data;
using System.Text.RegularExpressions;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Infrastructure.Configuration;

namespace KLOP.Core.Infrastructure.Persistence;

public interface IDatabaseInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken);
}

public sealed class SqliteDatabaseInitializer(
    DatabaseProviderOptions options,
    IDatabaseConnectionFactory connectionFactory) : IDatabaseInitializer
{
    private const string ResourcePrefix = "KLOP.Core.Infrastructure.DatabaseScripts.";
    private const string SchemaPrefix = ResourcePrefix + "Schema.";
    private const string SeedPrefix = ResourcePrefix + "Seeds.";
    private readonly Assembly _assembly = typeof(SqliteDatabaseInitializer).Assembly;
    private static readonly Regex VersionPattern = new(@"\.(\d{3})_", RegexOptions.CultureInvariant);

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (options.Provider != DatabaseProvider.Sqlite)
        {
            throw new InvalidOperationException("The SQLite initializer cannot initialize a non-SQLite provider.");
        }

        await using var connection = connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        try
        {
            var schemaScripts = GetScripts(SchemaPrefix);
            var seedScripts = GetScripts(SeedPrefix);
            var currentVersion = await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("PRAGMA user_version", transaction: transaction, cancellationToken: cancellationToken));
            var latestVersion = schemaScripts.Keys.DefaultIfEmpty(0).Max();
            if (currentVersion > latestVersion)
            {
                throw new InvalidOperationException(
                    $"The SQLite database version {currentVersion} is newer than the supported version {latestVersion}.");
            }

            for (var version = currentVersion + 1; version <= latestVersion; version++)
            {
                if (!schemaScripts.TryGetValue(version, out var resourceName))
                {
                    throw new InvalidOperationException($"SQLite migration {version:000} is missing.");
                }

                await ExecuteResourceAsync(connection, transaction, resourceName, cancellationToken);
                var appliedVersion = await connection.ExecuteScalarAsync<int>(
                    new CommandDefinition("PRAGMA user_version", transaction: transaction, cancellationToken: cancellationToken));
                if (appliedVersion != version)
                {
                    throw new InvalidOperationException(
                        $"SQLite migration {version:000} did not set the expected database version.");
                }
            }

            foreach (var resourceName in seedScripts
                         .Where(item => item.Key <= latestVersion)
                         .OrderBy(item => item.Key)
                         .Select(item => item.Value))
            {
                await ExecuteResourceAsync(connection, transaction, resourceName, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private SortedDictionary<int, string> GetScripts(string prefix)
    {
        var scripts = new SortedDictionary<int, string>();
        foreach (var resourceName in _assembly.GetManifestResourceNames()
                     .Where(name => name.StartsWith(prefix, StringComparison.Ordinal)))
        {
            var match = VersionPattern.Match(resourceName);
            if (!match.Success
                || !int.TryParse(match.Groups[1].Value, out var version)
                || !scripts.TryAdd(version, resourceName))
            {
                throw new InvalidOperationException($"Database script resource '{resourceName}' has an invalid or duplicate version.");
            }
        }

        return scripts;
    }

    private async Task ExecuteResourceAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        string resourceName,
        CancellationToken cancellationToken)
    {
        await using var stream = _assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Database script '{resourceName}' could not be opened.");
        using var reader = new StreamReader(stream);
        var script = await reader.ReadToEndAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            script,
            transaction: transaction,
            cancellationToken: cancellationToken));
    }
}
