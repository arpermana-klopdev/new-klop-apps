using System.Reflection;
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
    private readonly Assembly _assembly = typeof(SqliteDatabaseInitializer).Assembly;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (options.Provider != DatabaseProvider.Sqlite)
        {
            throw new InvalidOperationException("The SQLite initializer cannot initialize a non-SQLite provider.");
        }

        await using var connection = connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var resourceName in _assembly.GetManifestResourceNames()
                         .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                         .Order(StringComparer.Ordinal))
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

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
