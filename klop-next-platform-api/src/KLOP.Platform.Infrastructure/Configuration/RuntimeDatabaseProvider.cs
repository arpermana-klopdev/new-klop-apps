using Microsoft.Extensions.Configuration;

namespace KLOP.Platform.Infrastructure;

public enum RuntimeDatabaseProvider
{
    SqlServer,
    SQLite
}

public static class RuntimeDatabaseProviderSelection
{
    public static RuntimeDatabaseProvider Resolve(IConfiguration configuration, bool isDevelopment)
    {
        var configuredProvider = configuration["Database:Provider"];
        var provider = string.IsNullOrWhiteSpace(configuredProvider)
            ? RuntimeDatabaseProvider.SqlServer
            : configuredProvider.Trim().ToUpperInvariant() switch
            {
                "SQLSERVER" => RuntimeDatabaseProvider.SqlServer,
                "SQLITE" => RuntimeDatabaseProvider.SQLite,
                _ => throw new InvalidOperationException("Database:Provider must be SqlServer or SQLite.")
            };

        if (provider == RuntimeDatabaseProvider.SQLite && !isDevelopment)
            throw new InvalidOperationException("SQLite is only available in the Development environment.");

        return provider;
    }
}
