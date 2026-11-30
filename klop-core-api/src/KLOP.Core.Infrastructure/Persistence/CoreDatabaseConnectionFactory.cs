using System.Data.Common;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Infrastructure.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class CoreDatabaseConnectionFactory(DatabaseProviderOptions options) : IDatabaseConnectionFactory
{
    public DbConnection CreateConnection()
    {
        return options.Provider switch
        {
            DatabaseProvider.Sqlite => CreateSqliteConnection(),
            DatabaseProvider.SqlServer => new SqlConnection(options.ConnectionString),
            _ => throw new NotSupportedException($"Database provider '{options.Provider}' is not supported.")
        };
    }

    private DbConnection CreateSqliteConnection()
    {
        var builder = new SqliteConnectionStringBuilder(options.ConnectionString);
        if (!string.Equals(builder.DataSource, ":memory:", StringComparison.Ordinal))
        {
            var fullPath = Path.GetFullPath(
                builder.DataSource,
                options.BaseDirectory ?? Directory.GetCurrentDirectory());
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            builder.DataSource = fullPath;
        }

        builder.ForeignKeys = true;
        return new SqliteConnection(builder.ToString());
    }
}
