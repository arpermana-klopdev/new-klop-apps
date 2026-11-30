using System.Security.Claims;
using KLOP.Core.Api.Logging;
using KLOP.Core.Api.Middleware;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KLOP.Core.UnitTests;

public sealed class OperationalRequestLoggingTests
{
    [Fact]
    public async Task RequestLogOmitsSecretsFromHeadersQueryCorrelationAndExceptions()
    {
        const string secret = "synthetic-api-secret-must-not-be-logged";
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/v1/configurations";
        context.Request.QueryString = new QueryString($"?api_key={secret}");
        context.Request.Headers["X-API-Key"] = secret;
        context.Request.Headers.Authorization = secret;
        context.Items["X-Correlation-ID"] = "unsafe-correlation-value";
        context.TraceIdentifier = "unsafe/request-id";
        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        context.SetEndpoint(new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse("api/v1/configurations"),
            0,
            new EndpointMetadataCollection(),
            "Configurations.Get"));
        var sink = new RecordingOperationalLogSink();
        var middleware = new OperationalRequestLoggingMiddleware(
            _ => throw new InvalidOperationException(secret),
            NullLogger<OperationalRequestLoggingMiddleware>.Instance,
            sink);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        var entry = Assert.Single(sink.Entries);
        var persistedValues = System.Text.Json.JsonSerializer.Serialize(entry);
        Assert.Equal("/api/v1/configurations", entry.RouteTemplate);
        Assert.Equal(StatusCodes.Status500InternalServerError, entry.HttpStatusCode);
        Assert.Null(entry.CorrelationId);
        Assert.Null(entry.RequestId);
        Assert.Null(entry.SanitizedException);
        Assert.DoesNotContain(secret, persistedValues, StringComparison.Ordinal);
    }

    [Fact]
    public void BufferDropsWhenFullAndDoesNotBlockTheCaller()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var buffer = new OperationalLogBuffer(services.GetRequiredService<IServiceScopeFactory>());

        for (var index = 0; index < 512; index++)
        {
            Assert.True(buffer.TryWrite(CreateLogEntry()));
        }

        Assert.False(buffer.TryWrite(CreateLogEntry()));
        Assert.Equal(1, buffer.DroppedCount);
    }

    [Fact]
    public async Task PersistenceFailureIsIsolatedAndAcceptedRecordsAreDrainedOnShutdown()
    {
        var services = new ServiceCollection()
            .AddScoped<IApplicationLogRepository, ThrowingApplicationLogRepository>()
            .BuildServiceProvider();
        var buffer = new OperationalLogBuffer(services.GetRequiredService<IServiceScopeFactory>());
        await buffer.StartAsync(CancellationToken.None);

        Assert.True(buffer.TryWrite(CreateLogEntry()));
        await buffer.StopAsync(CancellationToken.None);

        Assert.Equal(1, buffer.DroppedCount);
        await services.DisposeAsync();
    }

    private static ApplicationLogEntry CreateLogEntry() => new(
        Guid.NewGuid(),
        DateTimeOffset.UtcNow,
        "Information",
        "KLOP.Core.Api",
        "Development",
        "KLOP.Core.Api.Middleware.OperationalRequestLoggingMiddleware",
        "http.request.completed",
        "HTTP request completed",
        """{"httpMethod":"GET","routeTemplate":"/api/v1/system/health","httpStatusCode":200,"durationMilliseconds":1}""",
        null,
        null,
        null,
        null,
        null,
        "GET",
        "/api/v1/system/health",
        200,
        1,
        null);

    private sealed class RecordingOperationalLogSink : IOperationalLogSink
    {
        public List<ApplicationLogEntry> Entries { get; } = [];

        public bool TryWrite(ApplicationLogEntry logEntry)
        {
            Entries.Add(logEntry);
            return true;
        }
    }

    private sealed class ThrowingApplicationLogRepository : IApplicationLogRepository
    {
        public Task InsertAsync(ApplicationLogEntry logEntry, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("synthetic database failure");
    }
}
