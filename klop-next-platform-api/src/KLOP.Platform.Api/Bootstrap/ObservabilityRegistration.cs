using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using KLOP.Platform.Api.Logging;
using KLOP.Platform.Infrastructure.Core;
using Serilog.Debugging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace KLOP.Platform.Api.Bootstrap;

public static class ObservabilityRegistration
{
    public static void AddPlatformObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddHttpContextAccessor();
        SelfLog.Enable(TextWriter.Synchronized(Console.Error));
        CompactFileLogSettings? fileSettings = null;
        try
        {
            fileSettings = CompactFileLogSettings.Load(builder.Configuration, builder.Environment.ContentRootPath);
        }
        catch (Exception)
        {
            CompactLoggingFallback.Report("FILE_LOGGING_UNAVAILABLE");
        }
        builder.Host.UseSerilog((context, services, logger) =>
        {
            var configuredLogger = logger
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Filter.ByExcluding(logEvent =>
                    IsAspNetCoreLog(logEvent) &&
                    services.GetRequiredService<IHttpContextAccessor>().HttpContext is { } httpContext &&
                    IsPrivateDocumentRequest(httpContext.Request.Path))
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "KLOP.Platform.Api")
                .Enrich.WithProperty("Environment", context.HostingEnvironment.EnvironmentName)
                .Enrich.With(new PrivateRequestLogEnricher(services.GetRequiredService<IHttpContextAccessor>()))
                .WriteTo.Console(outputTemplate:
                    "[{Timestamp:yyyy-MM-ddTHH:mm:ss.fff}Z {Level:u3}] {Message:lj} {CorrelationId}{NewLine}{Exception}");
            if (fileSettings is not null)
                CompactFileLogSink.TryAdd(configuredLogger, fileSettings,
                    _ => CompactLoggingFallback.Report("FILE_LOGGING_UNAVAILABLE"));
        });

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("KLOP.Platform.Api"))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                {
                    options.RecordException = false;
                    options.Filter = context => !IsPrivateDocumentRequest(context.Request.Path);
                })
                .AddHttpClientInstrumentation(options =>
                {
                    options.RecordException = false;
                    options.FilterHttpRequestMessage = request =>
                        !request.Options.TryGetValue(CoreHttpClient.PrivateRequestMarker, out var isPrivate) || !isPrivate;
                })
                .AddSqlClientInstrumentation(options => options.RecordException = false))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation());

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            openTelemetry.WithTracing(tracing => tracing.AddOtlpExporter());
            openTelemetry.WithMetrics(metrics => metrics.AddOtlpExporter());
        }
    }

    private static bool IsAspNetCoreLog(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue("SourceContext", out var source) &&
        source is ScalarValue { Value: string name } &&
        (name.Equals("Microsoft.AspNetCore", StringComparison.Ordinal) ||
         name.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal));

    private static bool IsPrivateDocumentRequest(PathString path)
    {
        var segments = path.Value?.Split('/');
        return segments is { Length: >= 6 } &&
            segments[1].Equals("api", StringComparison.OrdinalIgnoreCase) &&
            segments[2].Equals("v1", StringComparison.OrdinalIgnoreCase) &&
            segments[3].Equals("tenants", StringComparison.OrdinalIgnoreCase) &&
            segments[4].Length > 0 &&
            (segments[5].Equals("document-types", StringComparison.OrdinalIgnoreCase) ||
             segments[5].Equals("document-groups", StringComparison.OrdinalIgnoreCase) ||
             segments[5].Equals("documents", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class PrivateRequestLogEnricher(IHttpContextAccessor accessor) : ILogEventEnricher
    {
        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
        {
            if (accessor.HttpContext is { } context && IsPrivateDocumentRequest(context.Request.Path))
                logEvent.RemovePropertyIfPresent("RequestPath");
        }
    }
}