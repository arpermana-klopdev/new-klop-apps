using System.Net;
using System.Threading.RateLimiting;
using FluentValidation;
using KLOP.Platform.Api;
using KLOP.Platform.Application;
using KLOP.Platform.Application.Core;
using KLOP.Platform.Infrastructure;
using KLOP.Platform.Infrastructure.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KLOP.Platform.Api.Bootstrap;

public static class ServiceRegistration
{
    public static async Task AddPlatformServicesAsync(this WebApplicationBuilder builder)
    {
        var environment = builder.Environment;
        var configuration = builder.Configuration;
        var services = builder.Services;

        if (!environment.IsDevelopment() && !environment.IsProduction())
            throw new InvalidOperationException("Only Development and Production environments are supported.");
        var databaseProvider = RuntimeDatabaseProviderSelection.Resolve(configuration, environment.IsDevelopment());
        if (databaseProvider == RuntimeDatabaseProvider.SQLite &&
            !string.IsNullOrWhiteSpace(configuration["KeyVault:VaultUri"]))
            throw new InvalidOperationException("Key Vault is not available with the SQLite Development provider.");
        var allowedHosts = configuration["AllowedHosts"];
        if (string.IsNullOrWhiteSpace(allowedHosts) ||
            (environment.IsProduction() && allowedHosts.Split(';').Any(host => host.Trim() == "*")))
            throw new InvalidOperationException("AllowedHosts must be explicitly configured; wildcard hosts are not allowed in Production.");

        builder.AddPlatformObservability();
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 64 * 1024);
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer<BearerSecurityDocumentTransformer>();
            options.AddDocumentTransformer<HealthReadinessDocumentTransformer>();
            options.AddOperationTransformer<BearerSecurityOperationTransformer>();
            options.AddOperationTransformer<LegalDocumentUploadOperationTransformer>();
        });
        services.AddValidatorsFromAssemblyContaining<RegistrationRequestValidator>();

        var trustedProxyAddresses = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            foreach (var address in trustedProxyAddresses)
            {
                if (!IPAddress.TryParse(address, out var proxy))
                    throw new InvalidOperationException("ForwardedHeaders:KnownProxies contains an invalid IP address.");
                options.KnownProxies.Add(proxy);
            }
        });

        var developmentTermsBypassEnabled = databaseProvider == RuntimeDatabaseProvider.SQLite
            ? false
            : configuration.GetValue<bool>("Registration:DevelopmentTermsBypassEnabled");

        SqlConnectionFactory? sqlConnectionFactory = null;
        SqliteConnectionFactory? sqliteConnectionFactory = null;
        IRuntimeConfigurationReader? sqliteConfigurationReader = null;
        RuntimeSettings settings;
        if (databaseProvider == RuntimeDatabaseProvider.SqlServer)
        {
            sqlConnectionFactory = new SqlConnectionFactory(configuration, environment.IsDevelopment());
            await using var configurationReader = new SqlServerRuntimeConfigurationReader(sqlConnectionFactory);
            settings = await RuntimeSettings.Load(configurationReader, developmentTermsBypassEnabled);
        }
        else
        {
            sqliteConnectionFactory = new SqliteConnectionFactory(configuration);
            sqliteConfigurationReader = new SqliteRuntimeConfigurationReader(sqliteConnectionFactory);
            settings = await RuntimeSettings.Load(sqliteConfigurationReader, developmentTermsBypassEnabled);
        }
        RegistrationPolicyRules.ValidateRuntime(settings, environment.IsDevelopment());
        if (environment.IsProduction() && !settings.SmtpRequireTls)
            throw new InvalidOperationException("SMTP TLS must be enabled in Production.");

        services.AddScoped<ValidationFilter>();
        services.AddControllers(options =>
            {
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                options.Filters.AddService<ValidationFilter>();
                options.Conventions.Add(new PlatformApiControllerConvention(
                    settings.DevelopmentTermsBypassEnabled,
                    configuration.GetValue<bool>("PlatformLegalDocuments:AdministrationEnabled")));
            })
            .ConfigureApiBehaviorOptions(options =>
            {
                options.InvalidModelStateResponseFactory = ValidationFilter.InvalidModelState;
            });

        services.AddCors(options => options.AddPolicy("spa", policy =>
            policy.WithOrigins(settings.AllowedOrigin)
                .WithMethods("GET", "POST", "PUT", "DELETE")
                .WithHeaders("Authorization", "Content-Type", "X-Correlation-Id", "Idempotency-Key")
                .WithExposedHeaders("X-Correlation-Id")
                .AllowCredentials()));

        var keyVaultSecrets = new KeyVaultSecrets(configuration);
        var keyMaterial = await KeyMaterial.Load(configuration, environment, settings, keyVaultSecrets,
            CancellationToken.None);

        if (databaseProvider == RuntimeDatabaseProvider.SqlServer)
        {
            services.AddPlatformInfrastructure(sqlConnectionFactory!, settings, keyVaultSecrets, keyMaterial);
            services.AddHealthChecks().AddCheck<SqlServerReadinessCheck>("sql-server", tags: ["ready"]);
        }
        else
        {
            services.AddPlatformSqliteInfrastructure(sqliteConnectionFactory!, settings, keyVaultSecrets, keyMaterial);
            services.AddSingleton(sqliteConfigurationReader!);
            services.AddHealthChecks().AddCheck<SqliteReadinessCheck>("sqlite", tags: ["ready"]);
        }
        services.AddSingleton<PasswordCodec>();
        services.AddScoped<AuthenticationService>();
        services.AddScoped<TenantManagementService>();
        services.AddScoped<TenantPermissionDiscoveryService>();
        services.AddSingleton(new DocumentGatewayAuthorizationOptions
        {
            MappingApproved = configuration.GetValue<bool>("DocumentGateway:MappingApproved"),
            DeploymentNamespace = configuration["DocumentGateway:DeploymentNamespace"] ?? ""
        });
        services.AddScoped<DocumentGatewayAuthorizationService>();
        services.AddSingleton<ICoreClient, DeferredCoreClient>();
        services.AddScoped<LegalTermsService>();
        services.AddScoped<LegalDocumentsService>();
        services.AddScoped<OnboardingService>();
        services.AddScoped<PlatformRegistrationPermissionService>();
        services.AddScoped<PlatformRegistrationService>();
        services.AddScoped<RolePermissionMatrixService>();
        services.AddScoped<NotificationManagementService>();
        services.AddScoped<SystemConfigurationService>();
        services.AddScoped<IAuthorizationHandler, TenantPermissionHandler>();
        services.AddScoped<IAuthorizationHandler, PlatformPermissionHandler>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = settings.AuthRequestsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await ApiHelpers.Error(context.HttpContext, StatusCodes.Status429TooManyRequests,
                    "RATE_LIMITED", "Too many requests.").ExecuteAsync(context.HttpContext);
            };
        });

        builder.AddPlatformAuthentication(settings, keyMaterial);
    }
}