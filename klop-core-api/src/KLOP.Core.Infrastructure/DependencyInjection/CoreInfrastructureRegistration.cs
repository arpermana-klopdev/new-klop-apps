using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Infrastructure.Configuration;
using KLOP.Core.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KLOP.Core.Infrastructure.DependencyInjection;

public static class CoreInfrastructureRegistration
{
    public static IServiceCollection AddCoreInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string? contentRootPath = null)
    {
        var providerValue = configuration["KlopCore:Database:Provider"] ?? "Sqlite";
        if (!Enum.TryParse<DatabaseProvider>(providerValue, ignoreCase: true, out var provider)
            || !Enum.IsDefined(provider))
        {
            throw new InvalidOperationException($"Unsupported database provider '{providerValue}'.");
        }

        var connectionString = provider switch
        {
            DatabaseProvider.Sqlite => configuration.GetConnectionString("KlopCoreSqlite")
                ?? "Data Source=App_Data/KlopCoreDB.db;Foreign Keys=True",
            DatabaseProvider.SqlServer => configuration.GetConnectionString("KlopCoreSqlServer")
                ?? throw new InvalidOperationException(
                    "The Production SQL Server connection string is on HOLD and must be explicitly configured."),
            _ => throw new NotSupportedException($"Database provider '{provider}' is not supported.")
        };

        services.AddSingleton(new DatabaseProviderOptions(provider, connectionString, contentRootPath));
        services.AddSingleton<IDatabaseConnectionFactory, CoreDatabaseConnectionFactory>();
        services.AddSingleton<SqliteNamedQueryCatalog>();
        services.AddScoped<IUnitOfWork, CoreUnitOfWork>();
        services.AddScoped<IIdentityRepository, IdentityRepository>();
        services.AddScoped<IConfigurationRepository, ConfigurationRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IApplicationLogRepository, ApplicationLogRepository>();
        services.AddScoped<ISecurityEventWriter, SecurityEventWriter>();
        services.AddScoped<IReadinessCheck, DatabaseReadinessCheck>();
        services.AddSingleton<IDatabaseInitializer, SqliteDatabaseInitializer>();
        return services;
    }
}
