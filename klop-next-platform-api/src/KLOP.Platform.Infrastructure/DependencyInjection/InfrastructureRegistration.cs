using KLOP.Platform.Application;
using Microsoft.Extensions.DependencyInjection;

namespace KLOP.Platform.Infrastructure;

public static class InfrastructureRegistration
{
    public static IServiceCollection AddPlatformInfrastructure(
        this IServiceCollection services,
        SqlConnectionFactory connectionFactory,
        RuntimeSettings runtimeSettings,
        IKeyVaultSecrets keyVaultSecrets,
        KeyMaterial keyMaterial)
    {
        services.AddSingleton(connectionFactory);
        services.AddSingleton(runtimeSettings);
        services.AddSingleton<IPlatformRuntimeSettings>(runtimeSettings);
        services.AddSingleton<IPasswordPolicy>(runtimeSettings);
        services.AddSingleton(keyVaultSecrets);
        services.AddSingleton(keyMaterial);
        services.AddSingleton<TokenIssuer>();
        services.AddSingleton<IAccessTokenIssuer>(provider => provider.GetRequiredService<TokenIssuer>());
        services.AddScoped<IPlatformRepository, KlopRepository>();
        services.AddScoped<ITenantPermissionRepository>(provider =>
            provider.GetRequiredService<IPlatformRepository>());
        services.AddScoped<IRegistrationRepository, KlopRepository>();
        services.AddScoped<IPlatformRegistrationRepository, KlopRepository>();
        services.AddScoped<IPlatformPermissionRepository, KlopRepository>();
        services.AddScoped<IRolePermissionMatrixRepository, KlopRepository>();
        services.AddScoped<ILegalDocumentsRepository, KlopRepository>();
        services.AddScoped<INotificationManagementRepository, KlopRepository>();
        services.AddScoped<ISystemConfigurationRepository, KlopRepository>();
        services.AddSingleton<ISmtpMailTransport, SmtpMailTransport>();
        services.AddSingleton<ILegalDocumentStorage, FileSystemLegalDocumentStorage>();
        services.AddTransient<IVerificationEmailSender, SmtpVerificationEmailSender>();
        return services;
    }

    public static IServiceCollection AddPlatformSqliteInfrastructure(
        this IServiceCollection services,
        SqliteConnectionFactory connectionFactory,
        RuntimeSettings runtimeSettings,
        IKeyVaultSecrets keyVaultSecrets,
        KeyMaterial keyMaterial)
    {
        var registrationConnectionFactory = new SqliteRegistrationConnectionFactory(
            connectionFactory, RuntimeDatabaseProvider.SQLite, isDevelopment: true);
        services.AddSingleton(connectionFactory);
        services.AddSingleton(registrationConnectionFactory);
        services.AddSingleton(runtimeSettings);
        services.AddSingleton<IPlatformRuntimeSettings>(runtimeSettings);
        services.AddSingleton<IPasswordPolicy>(runtimeSettings);
        services.AddSingleton(keyVaultSecrets);
        services.AddSingleton(keyMaterial);
        services.AddSingleton<TokenIssuer>();
        services.AddSingleton<IAccessTokenIssuer>(provider => provider.GetRequiredService<TokenIssuer>());
        services.AddScoped<SqliteReadOnlyRepository>();
        services.AddScoped<IPlatformRepository>(provider =>
            SqliteRepositoryProxy.Create<IPlatformRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddScoped<ITenantPermissionRepository>(provider =>
            provider.GetRequiredService<IPlatformRepository>());
        services.AddScoped<IRegistrationRepository>(provider =>
            SqliteRepositoryProxy.Create<IRegistrationRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddScoped<IPlatformRegistrationRepository>(provider =>
            SqliteRepositoryProxy.Create<IPlatformRegistrationRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddScoped<IPlatformPermissionRepository>(provider =>
            SqliteRepositoryProxy.Create<IPlatformPermissionRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddScoped<IRolePermissionMatrixRepository>(provider =>
            SqliteRepositoryProxy.Create<IRolePermissionMatrixRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddScoped<ILegalDocumentsRepository>(provider =>
            SqliteRepositoryProxy.Create<ILegalDocumentsRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddScoped<INotificationManagementRepository>(provider =>
            SqliteRepositoryProxy.Create<INotificationManagementRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddScoped<ISystemConfigurationRepository>(provider =>
            SqliteRepositoryProxy.Create<ISystemConfigurationRepository>(
                provider.GetRequiredService<SqliteReadOnlyRepository>()));
        services.AddSingleton<ILegalDocumentStorage, FileSystemLegalDocumentStorage>();
        services.AddTransient<IVerificationEmailSender, SqliteUnavailableEmailSender>();
        return services;
    }
}