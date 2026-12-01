using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KLOP.Core.Api.Authentication;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.Api.Controllers;

public abstract class DocumentControllerBase : ControllerBase
{
    protected DocumentActorContext GetActorContext()
    {
        var identity = VerifiedPlatformIdentityClaims.FromPrincipal(User);
        var serviceAccountId = User.FindFirstValue("service_account_id");
        if (identity is null || !Guid.TryParse(serviceAccountId, out var serviceAccountGuid))
        {
            throw new DocumentRequestException(
                StatusCodes.Status401Unauthorized,
                "verified-platform-identity-required",
                "A verified Platform identity is required.");
        }

        return new DocumentActorContext(
            identity.TenantReference,
            identity.ActorReference,
            serviceAccountGuid.ToString("D"),
            HttpContext.Items["X-Correlation-ID"]?.ToString(),
            identity.ScopeCode);
    }

    protected DocumentActorContext GetTenantActorContext()
    {
        var actor = GetActorContext();
        if (actor.ScopeCode != "TENANT" || string.IsNullOrWhiteSpace(actor.TenantReference))
        {
            throw new DocumentRequestException(
                StatusCodes.Status403Forbidden,
                "tenant-scope-required",
                "This operation requires a verified tenant identity.");
        }

        return actor;
    }

    protected string GetIdempotencyKey()
    {
        var values = Request.Headers["Idempotency-Key"];
        if (values.Count != 1
            || string.IsNullOrWhiteSpace(values[0])
            || values[0]!.Length > 128)
        {
            throw new DocumentRequestException(
                StatusCodes.Status400BadRequest,
                "valid-idempotency-key-required",
                "A valid Idempotency-Key header is required.");
        }

        return values[0]!;
    }

    protected static string CreateRequestFingerprint(object value)
    {
        var serialized = JsonSerializer.Serialize(value);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(serialized)));
    }

    protected static string SanitizeFileName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/'));
        name = string.Concat(name.Where(character => !char.IsControl(character))).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return "document.pdf";
        }

        return name.Length <= 180 ? name : name[..180];
    }

    protected static ProblemDetails DocumentProblem(int statusCode, string code, string title) => new()
    {
        Status = statusCode,
        Title = title,
        Extensions = { ["code"] = code }
    };
}
