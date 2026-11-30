using System.Data.Common;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace KLOP.Core.Api.Authorization;

public sealed class SecurityAuthorizationMiddlewareResultHandler(
    ISecurityEventWriter securityEventWriter,
    ILogger<SecurityAuthorizationMiddlewareResultHandler> logger)
    : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden)
        {
            Guid? serviceAccountId = Guid.TryParse(
                context.User.FindFirst("service_account_id")?.Value,
                out var parsedId)
                ? parsedId
                : null;

            try
            {
                await securityEventWriter.WriteAsync(
                    new SecurityEvent(
                        Guid.NewGuid(),
                        DateTimeOffset.UtcNow,
                        "authorization.denied",
                        "failure",
                        serviceAccountId,
                        null,
                        context.Items["X-Correlation-ID"]?.ToString(),
                        context.TraceIdentifier),
                    context.RequestAborted);
            }
            catch (DbException)
            {
                logger.LogWarning("Authorization denial could not be persisted as a security event.");
            }
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }
}
