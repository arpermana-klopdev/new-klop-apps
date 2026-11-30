namespace KLOP.Core.Infrastructure.Configuration;

public enum DatabaseProvider
{
    Sqlite,
    SqlServer
}

public sealed record DatabaseProviderOptions(
    DatabaseProvider Provider,
    string ConnectionString,
    string? BaseDirectory = null);
