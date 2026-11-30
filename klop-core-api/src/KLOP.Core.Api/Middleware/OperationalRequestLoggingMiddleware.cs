using System.Diagnostics;
using KLOP.Core.Api.Logging;

namespace KLOP.Core.Api.Middleware;

public sealed class OperationalRequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<OperationalRequestLoggingMiddleware> logger,
    IOperationalLogSink operationalLogSink)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();
        var statusCode = StatusCodes.Status200OK;
        try
        {
            await next(context);
            statusCode = context.Response.StatusCode;
        }
        catch
        {
            statusCode = StatusCodes.Status500InternalServerError;
            throw;
        }
        finally
        {
            stopwatch.Stop();
            var logEntry = OperationalRequestLogFactory.Create(
                context,
                statusCode,
                stopwatch.Elapsed.TotalMilliseconds);
            try
            {
                logger.Log(
                    statusCode >= 500 ? LogLevel.Error : statusCode >= 400 ? LogLevel.Warning : LogLevel.Information,
                    "HTTP request completed {HttpMethod} {RouteTemplate} {HttpStatusCode} in {DurationMilliseconds} ms",
                    logEntry.HttpMethod,
                    logEntry.RouteTemplate,
                    logEntry.HttpStatusCode,
                    logEntry.DurationMilliseconds);
            }
            catch
            {
            }

            try
            {
                operationalLogSink.TryWrite(logEntry);
            }
            catch
            {
            }
        }
    }
}
