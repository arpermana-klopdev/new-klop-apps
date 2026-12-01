using System.Security.Claims;
using KLOP.Core.Api.Authentication;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace KLOP.Core.Api.Filters;

public sealed class DocumentAuditActionFilter(
    IDocumentManagementRepository repository,
    ILogger<DocumentAuditActionFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        var executed = await next();
        var actor = GetActor(context.HttpContext.User, context.HttpContext);
        if (actor is null)
        {
            return;
        }

        var statusCode = executed.Exception switch
        {
            DocumentRequestException exception => exception.StatusCode,
            not null => StatusCodes.Status500InternalServerError,
            _ => GetStatusCode(executed.Result, context.HttpContext.Response.StatusCode)
        };
        var outcome = statusCode is >= 200 and < 400 ? "success" : "failure";
        var actionCode = $"document.api.{context.RouteData.Values["controller"]}.{context.RouteData.Values["action"]}"
            .ToLowerInvariant();

        try
        {
            await repository.RecordRequestAuditAsync(
                actor,
                actionCode,
                outcome,
                statusCode,
                context.HttpContext.RequestAborted);
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            logger.LogWarning("Document API audit persistence failed.");
        }
    }

    private static DocumentActorContext? GetActor(ClaimsPrincipal principal, HttpContext httpContext)
    {
        var identity = VerifiedPlatformIdentityClaims.FromPrincipal(principal);
        var serviceAccountId = principal.FindFirst("service_account_id")?.Value;
        if (identity is null || !Guid.TryParse(serviceAccountId, out var serviceAccountGuid))
        {
            return null;
        }

        return new DocumentActorContext(
            identity.TenantReference,
            identity.ActorReference,
            serviceAccountGuid.ToString("D"),
            httpContext.Items["X-Correlation-ID"]?.ToString(),
            identity.ScopeCode);
    }

    private static int GetStatusCode(IActionResult? result, int fallbackStatusCode) =>
        result is IStatusCodeActionResult statusResult && statusResult.StatusCode is { } status
            ? status
            : fallbackStatusCode;
}
