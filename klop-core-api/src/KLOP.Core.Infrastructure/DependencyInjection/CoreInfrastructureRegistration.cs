using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Abstractions.Storage;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Infrastructure.Configuration;
using KLOP.Core.Infrastructure.Persistence;
using KLOP.Core.Infrastructure.Storage;
using Amazon;
using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KLOP.Core.Infrastructure.DependencyInjection;

public static class CoreInfrastructureRegistration
{
    public static IServiceCollection AddCoreInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string? contentRootPath = null,
        string environmentName = "Development")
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
        RegisterDocumentStorage(services, configuration, contentRootPath, environmentName);
        services.AddSingleton<SqliteNamedQueryCatalog>();
        services.AddScoped<IUnitOfWork, CoreUnitOfWork>();
        services.AddScoped<IIdentityRepository, IdentityRepository>();
        services.AddScoped<IConfigurationRepository, ConfigurationRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IDocumentManagementRepository, DocumentManagementRepository>();
        services.AddScoped<IApplicationLogRepository, ApplicationLogRepository>();
        services.AddScoped<ISecurityEventWriter, SecurityEventWriter>();
        services.AddScoped<IReadinessCheck, DatabaseReadinessCheck>();
        services.AddSingleton<IDatabaseInitializer, SqliteDatabaseInitializer>();
        return services;
    }

    private static void RegisterDocumentStorage(
        IServiceCollection services,
        IConfiguration configuration,
        string? contentRootPath,
        string environmentName)
    {
        var storageProvider = configuration["KlopCore:DocumentStorage:Provider"];
        var localRoot = configuration["KlopCore:DocumentStorage:LocalRootPath"];
        var bucketName = configuration["KlopCore:DocumentStorage:BucketName"];
        var region = configuration["KlopCore:DocumentStorage:Region"];
        var options = new DocumentStorageOptions(storageProvider ?? string.Empty, localRoot, bucketName, region);

        if (storageProvider == "Local" && environmentName == "Development")
        {
            if (string.IsNullOrWhiteSpace(localRoot))
            {
                throw new InvalidOperationException("Development local document storage requires an explicit root path.");
            }

            var root = Path.GetFullPath(localRoot, contentRootPath ?? Directory.GetCurrentDirectory());
            services.AddSingleton(options);
            services.AddSingleton<IObjectStorage>(_ => new LocalFileObjectStorage(root));
            return;
        }

        if (storageProvider == "S3" && environmentName == "Production")
        {
            if (string.IsNullOrWhiteSpace(bucketName) || string.IsNullOrWhiteSpace(region))
            {
                throw new InvalidOperationException(
                    "Production S3 document storage requires an explicit bucket and region; local fallback is disabled.");
            }

            services.AddSingleton(options);
            services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(RegionEndpoint.GetBySystemName(region)));
            services.AddSingleton<IS3ObjectClient, AwsS3ObjectClient>();
            services.AddSingleton<IObjectStorage, S3ObjectStorage>();
            return;
        }

        throw new InvalidOperationException(
            "Document storage must be explicitly configured as Local in Development or S3 in Production.");
    }
}
