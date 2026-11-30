using System.Data.Common;
using System.Security.Claims;
using System.Text.Encodings.Web;
using KLOP.Core.Application.Abstractions.Security;
using KLOP.Core.Application.Features.Identity;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace KLOP.Core.Api.Authentication;

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyAuthenticator authenticator,
    ISecurityEventWriter securityEventWriter)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyAuthenticationDefaults.HeaderName, out var values))
        {
            await RecordSecurityEventAsync("authentication.failed", "failure", null);
            return AuthenticateResult.NoResult();
        }

        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
        {
            await RecordSecurityEventAsync("authentication.failed", "failure", null);
            return AuthenticateResult.Fail("A valid service API key is required.");
        }

        var presentedKey = values[0]!;
        AuthenticatedServiceAccount? account;
        try
        {
            account = await authenticator.AuthenticateAsync(presentedKey, Context.RequestAborted);
        }
        catch (DbException)
        {
            Context.Items["credential-store-unavailable"] = true;
            Logger.LogWarning("Authentication failed closed because the credential store is unavailable.");
            return AuthenticateResult.Fail("Service authentication is temporarily unavailable.");
        }

        if (account is null)
        {
            await RecordSecurityEventAsync("authentication.failed", "failure", ExtractKeyIdentifier(presentedKey));
            return AuthenticateResult.Fail("A valid service API key is required.");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString("D")),
            new(ClaimTypes.Name, account.Code),
            new("service_account_id", account.Id.ToString("D")),
            new("service_account_code", account.Code),
            new("service_account_display_name", account.DisplayName),
            new("service_account_type", account.AccountType)
        };
        claims.AddRange(account.Permissions.Select(permission => new Claim("permission", permission)));
        var identity = new ClaimsIdentity(claims, ApiKeyAuthenticationDefaults.Scheme);
        await RecordSecurityEventAsync(
            "authentication.succeeded",
            "success",
            ExtractKeyIdentifier(presentedKey),
            account.Id);
        return AuthenticateResult.Success(new AuthenticationTicket(
            new ClaimsPrincipal(identity),
            ApiKeyAuthenticationDefaults.Scheme));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var storeUnavailable = Context.Items.ContainsKey("credential-store-unavailable");
        Response.StatusCode = storeUnavailable
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status401Unauthorized;
        if (!storeUnavailable)
        {
            Response.Headers.WWWAuthenticate = ApiKeyAuthenticationDefaults.Scheme;
        }

        return Task.CompletedTask;
    }

    private async Task RecordSecurityEventAsync(
        string eventCode,
        string outcome,
        string? keyIdentifier,
        Guid? serviceAccountId = null)
    {
        try
        {
            await securityEventWriter.WriteAsync(
                new SecurityEvent(
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow,
                    eventCode,
                    outcome,
                    serviceAccountId,
                    keyIdentifier,
                    Context.Items["X-Correlation-ID"]?.ToString(),
                    Context.TraceIdentifier),
                Context.RequestAborted);
        }
        catch (DbException)
        {
            Logger.LogWarning("Security event persistence failed; no credential data was logged.");
        }
    }

    private static string? ExtractKeyIdentifier(string presentedKey)
    {
        var parts = presentedKey.Split('_', 3);
        return parts.Length == 3
            && parts[0] == "kcp"
            && parts[1].Length == 32
            && parts[1].All(Uri.IsHexDigit)
            ? parts[1].ToLowerInvariant()
            : null;
    }
}
