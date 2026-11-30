using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using KLOP.Core.Domain.Entities;
using Microsoft.AspNetCore.Routing;

namespace KLOP.Core.Api.Logging;

public static partial class OperationalRequestLogFactory
{
    private const string ApplicationName = "KLOP.Core.Api";
    private const string SourceContext = "KLOP.Core.Api.Middleware.OperationalRequestLoggingMiddleware";
    private const string EventCode = "http.request.completed";
    private const string MessageTemplate = "HTTP request completed";

    public static ApplicationLogEntry Create(HttpContext context, int statusCode, double durationMilliseconds)
    {
        var method = SafeMethod(context.Request.Method);
        var rawRoute = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var route = SafeRouteTemplate(rawRoute is { Length: > 0 } && rawRoute[0] != '/'
            ? $"/{rawRoute}"
            : rawRoute);
        var correlationId = SafeGuid(context.Items["X-Correlation-ID"] as string)?.ToString("D");
        var traceId = SafeHexId(Activity.Current?.TraceId.ToHexString(), 32);
        var requestId = SafeRequestId(context.TraceIdentifier);
        var serviceAccountId = SafeGuid(context.User.FindFirst("service_account_id")?.Value);
        var boundedDuration = double.IsFinite(durationMilliseconds)
            ? Math.Clamp(durationMilliseconds, 0, 3_600_000)
            : 0;
        var level = statusCode >= 500
            ? "Error"
            : statusCode >= 400
                ? "Warning"
                : "Information";
        var properties = JsonSerializer.Serialize(new
        {
            httpMethod = method,
            routeTemplate = route,
            httpStatusCode = statusCode,
            durationMilliseconds = boundedDuration
        });

        return new ApplicationLogEntry(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            level,
            ApplicationName,
            "Development",
            SourceContext,
            EventCode,
            MessageTemplate,
            properties,
            correlationId,
            traceId,
            requestId,
            serviceAccountId,
            null,
            method,
            route,
            statusCode,
            boundedDuration,
            null);
    }

    public static string SafeMethod(string? method) =>
        method is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS"
            ? method
            : "OTHER";

    private static string? SafeRouteTemplate(string? routeTemplate) =>
        routeTemplate is { Length: > 0 and <= 160 }
        && routeTemplate[0] == '/'
        && routeTemplate.All(character =>
            char.IsAsciiLetterOrDigit(character)
            || character is '/' or '{' or '}' or ':' or '-' or '_' or '.')
            ? routeTemplate
            : null;

    private static Guid? SafeGuid(string? value) =>
        Guid.TryParse(value, out var guid) ? guid : null;

    private static string? SafeHexId(string? value, int length) =>
        value is { Length: var valueLength }
        && valueLength == length
        && HexIdRegex().IsMatch(value)
            ? value.ToLowerInvariant()
            : null;

    private static string? SafeRequestId(string? value) =>
        value is { Length: > 0 and <= 64 }
        && RequestIdRegex().IsMatch(value)
            ? value
            : null;

    [GeneratedRegex("^[a-fA-F0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex HexIdRegex();

    [GeneratedRegex("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex RequestIdRegex();
}
