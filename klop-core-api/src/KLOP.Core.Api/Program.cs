using KLOP.Core.Api.Authentication;
using KLOP.Core.Api.Exceptions;
using KLOP.Core.Api.Extensions;
using KLOP.Core.Api.Middleware;
using KLOP.Core.Application.Abstractions.Configuration;
using KLOP.Core.Application.Abstractions.Security;
using KLOP.Core.Application.Features.Configuration;
using KLOP.Core.Application.Features.Identity;
using KLOP.Core.Infrastructure.Configuration;
using KLOP.Core.Infrastructure.DependencyInjection;
using KLOP.Core.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.OpenApi;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
if (!builder.Environment.IsDevelopment() && !builder.Environment.IsProduction())
{
    throw new InvalidOperationException("Only Development and Production environments are supported.");
}

builder.Host.UseSerilog((_, loggerConfiguration) =>
    loggerConfiguration.Enrich.FromLogContext()
        .Enrich.WithProperty("ApplicationName", "KLOP.Core.Api")
        .WriteTo.Console());

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
builder.Services.AddSingleton<IApiKeyAuthenticator, ApiKeyAuthenticator>();
builder.Services.AddScoped<IConfigurationCatalog, ConfigurationCatalog>();
builder.Services.AddCoreAuthorization();
builder.Services.AddCoreInfrastructure(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "KLOP CORE API",
        Version = "v1"
    });
    options.AddSecurityDefinition(ApiKeyAuthenticationDefaults.Scheme, new OpenApiSecurityScheme
    {
        Name = ApiKeyAuthenticationDefaults.HeaderName,
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Description = "Static service API key. Never send this value to an untrusted host."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference(ApiKeyAuthenticationDefaults.Scheme, document, null)] = []
    });
});
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("KLOP.Core.Api"))
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSqlClientInstrumentation();
        if (builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] is { Length: > 0 } endpoint)
        {
            tracing.AddOtlpExporter(options => options.Endpoint = new Uri(endpoint));
        }
    });

var app = builder.Build();
var databaseOptions = app.Services.GetRequiredService<DatabaseProviderOptions>();
if (app.Environment.IsDevelopment() && databaseOptions.Provider == DatabaseProvider.Sqlite)
{
    await app.Services.GetRequiredService<IDatabaseInitializer>()
        .InitializeAsync(app.Lifetime.ApplicationStopping);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
    {
        diagnosticContext.Set("CorrelationId", httpContext.Items["X-Correlation-ID"]);
        diagnosticContext.Set("RouteTemplate", httpContext.GetEndpoint()?.DisplayName);
    };
});

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/swagger"))
        {
            var authentication = await context.AuthenticateAsync(ApiKeyAuthenticationDefaults.Scheme);
            if (!authentication.Succeeded)
            {
                await context.ChallengeAsync(ApiKeyAuthenticationDefaults.Scheme);
                return;
            }

            context.User = authentication.Principal!;
        }

        await next(context);
    });
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.Run();

public partial class Program;
