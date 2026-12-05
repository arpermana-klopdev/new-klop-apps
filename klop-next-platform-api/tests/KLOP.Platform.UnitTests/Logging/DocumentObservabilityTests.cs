using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using KLOP.Platform.Api.Bootstrap;
using KLOP.Platform.Infrastructure.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace KLOP.Platform.UnitTests.Logging;

public sealed class DocumentObservabilityTests
{
    [Fact]
    public async Task PrivateDocumentRequestsDoNotExposePathsInTracesOrFrameworkLogs()
    {
        var logs = new RecordingSink();
        var activities = new RecordingProcessor();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Serilog:MinimumLevel:Default"] = "Information",
            ["Serilog:MinimumLevel:Override:Microsoft.AspNetCore"] = "Information",
            ["Logging:File:Path"] = ""
        });
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        builder.Services.AddSingleton<ILogEventSink>(logs);
        builder.AddPlatformObservability();
        builder.Services.AddOpenTelemetry().WithTracing(tracing => tracing.AddProcessor(activities));

        await using var app = builder.Build();
        var applicationLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Application.Test");
        app.Use(async (context, next) =>
        {
            applicationLogger.LogInformation("Safe application event");
            await next(context);
        });
        app.MapGet("/api/v1/tenants/{tenantId}/documents/{documentId}", () => Results.Ok());
        app.MapGet("/public", () => Results.Ok());
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single();
        var port = new Uri(address).Port;

        try
        {
            await SendRawRequest(port, "/api/v1/tenants/123456/documents/private-document?name=private-file");
            await SendRawRequest(port, "/API/V1/TENANTS/123456/DOCUMENT-GROUPS/private-group");
            await SendRawRequest(port, "/api/v1/tenants/123456/document-types?name=private-file");
            await SendRawRequest(port, "/api/v1/tenants/123456/documents/capabilities?name=private-file");
            await SendRawRequest(port, "/api/v1/tenants/123456/documents/upload-policy?name=private-file");
            await SendRawRequest(port, "/api/v1/tenants/42/documents-other/safe-path");

            using var client = new HttpClient();
            using var privateRequest = new HttpRequestMessage(HttpMethod.Get,
                $"{address}/api/v1/tenants/123456/documents/private-outbound?name=private-file");
            privateRequest.Options.Set(CoreHttpClient.PrivateRequestMarker, true);
            using var privateResponse = await client.SendAsync(privateRequest);
            privateResponse.EnsureSuccessStatusCode();
            using var publicResponse = await client.GetAsync($"{address}/public");
            publicResponse.EnsureSuccessStatusCode();
        }
        finally
        {
            await app.StopAsync();
        }

        var allLogs = string.Join('\n', logs.Events.Select(e => e.RenderMessage() + " " + string.Join(" ", e.Properties)));
        Assert.DoesNotContain("123456", allLogs);
        Assert.DoesNotContain("private-document", allLogs);
        Assert.DoesNotContain("private-group", allLogs);
        Assert.DoesNotContain("private-outbound", allLogs);
        Assert.DoesNotContain("private-file", allLogs);
        Assert.Contains("/public", allLogs);
        Assert.Contains("safe-path", allLogs);
        Assert.Contains("Safe application event", allLogs);

        var spans = activities.Activities.ToArray();
        var allTags = string.Join('\n', spans.SelectMany(activity => activity.TagObjects)
            .Select(tag => $"{tag.Key}={tag.Value}"));
        Assert.DoesNotContain("123456", allTags);
        Assert.DoesNotContain("private-", allTags);
        Assert.Contains("safe-path", allTags);
        Assert.Contains(spans, activity => activity.Kind == ActivityKind.Server &&
            activity.TagObjects.Any(tag => tag.Key == "http.route" && Equals(tag.Value, "/public")));
        Assert.Contains(spans, activity => activity.Kind == ActivityKind.Client &&
            activity.TagObjects.Any(tag => tag.Key == "url.full" && tag.Value?.ToString()?.EndsWith("/public") == true));
    }

    private static async Task SendRawRequest(int port, string target)
    {
        using var connection = new TcpClient();
        await connection.ConnectAsync(IPAddress.Loopback, port);
        await using var stream = connection.GetStream();
        var request = Encoding.ASCII.GetBytes($"GET {target} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(request);
        using var reader = new StreamReader(stream);
        await reader.ReadToEndAsync();
    }

    private sealed class RecordingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }

    private sealed class RecordingProcessor : BaseProcessor<Activity>
    {
        public ConcurrentQueue<Activity> Activities { get; } = new();
        public override void OnEnd(Activity data) => Activities.Enqueue(data);
    }
}
