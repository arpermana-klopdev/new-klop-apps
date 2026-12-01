using System.Text.Json;
using System.Security.Cryptography;
using KLOP.Core.Api.Authorization;
using KLOP.Core.Api.Filters;
using KLOP.Core.Application.Abstractions.Storage;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.Api.Controllers;

[ApiController]
[Route("api/v1")]
[ServiceFilter(typeof(DocumentAuditActionFilter))]
public sealed class DocumentManagementController(
    IDocumentManagementRepository repository,
    IObjectStorage objectStorage) : DocumentControllerBase
{
    [HttpGet("document-types")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<IReadOnlyCollection<DocumentTypeRecord>>> GetDocumentTypes(
        CancellationToken cancellationToken)
    {
        GetTenantActorContext();
        return Ok(await repository.GetDocumentTypesAsync(cancellationToken));
    }

    [HttpGet("document-groups")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<IReadOnlyCollection<DocumentGroupRecord>>> GetGroups(
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        return Ok(await repository.ListGroupsAsync(actor.TenantReference!, cancellationToken));
    }

    [HttpPost("document-groups")]
    [Authorize(Policy = CorePermissions.DocumentGroupManage)]
    public async Task<ActionResult<DocumentGroupRecord>> CreateGroup(
        [FromBody] SaveDocumentGroupRequest request,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        ValidateGroup(request);
        var group = await repository.CreateGroupAsync(
            actor,
            request.GroupName,
            request.Description,
            cancellationToken);
        return CreatedAtAction(nameof(GetGroup), new { groupId = group.GroupId }, group);
    }

    [HttpGet("document-groups/{groupId}")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<DocumentGroupRecord>> GetGroup(
        string groupId,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var group = await repository.GetGroupAsync(actor.TenantReference!, groupId, cancellationToken);
        return group is null ? NotFound() : Ok(group);
    }

    [HttpPut("document-groups/{groupId}")]
    [Authorize(Policy = CorePermissions.DocumentGroupManage)]
    public async Task<ActionResult<DocumentGroupRecord>> UpdateGroup(
        string groupId,
        [FromBody] UpdateDocumentGroupRequest request,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        ValidateGroup(request);
        if (request.ExpectedRowVersion < 1)
        {
            return BadRequest(DocumentProblem(400, "invalid-row-version", "A valid row version is required."));
        }

        var group = await repository.UpdateGroupAsync(
            actor,
            groupId,
            request.GroupName,
            request.Description,
            request.ExpectedRowVersion,
            cancellationToken);
        return group is null ? NotFound() : Ok(group);
    }

    [HttpPut("document-groups/{groupId}/documents/{documentId}")]
    [Authorize(Policy = CorePermissions.DocumentGroupManage)]
    public async Task<IActionResult> AddGroupMember(
        string groupId,
        string documentId,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        return await repository.AddGroupMemberAsync(actor, groupId, documentId, cancellationToken)
            ? NoContent()
            : NotFound();
    }

    [HttpDelete("document-groups/{groupId}/documents/{documentId}")]
    [Authorize(Policy = CorePermissions.DocumentGroupManage)]
    public async Task<IActionResult> RemoveGroupMember(
        string groupId,
        string documentId,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        return await repository.RemoveGroupMemberAsync(actor, groupId, documentId, cancellationToken)
            ? NoContent()
            : NotFound();
    }

    [HttpGet("documents")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<IReadOnlyCollection<DocumentRecord>>> GetDocuments(
        [FromQuery] string? groupId,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        return Ok(await repository.ListDocumentsAsync(actor.TenantReference!, groupId, cancellationToken));
    }

    [HttpGet("documents/{documentId}")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<DocumentRecord>> GetDocument(
        string documentId,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var document = await repository.GetDocumentAsync(actor.TenantReference!, documentId, cancellationToken);
        return document is null ? NotFound() : Ok(document);
    }

    [HttpGet("documents/{documentId}/versions")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<IReadOnlyCollection<DocumentVersionResponse>>> GetVersions(
        string documentId,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var versions = await repository.GetDocumentVersionsAsync(
            actor.TenantReference!,
            documentId,
            cancellationToken);
        return Ok(versions.Select(DocumentVersionResponse.From).ToArray());
    }

    [HttpPost("documents/{documentId}/versions")]
    [Authorize(Policy = CorePermissions.DocumentUpload)]
    [RequestSizeLimit(22L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 22L * 1024 * 1024)]
    public async Task<ActionResult<DocumentVersionResponse>> CreateVersion(
        string documentId,
        [FromForm] CreateDocumentVersionRequest request,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var idempotencyKey = GetIdempotencyKey();
        if (request.ExpectedCurrentVersion < 1 || request.File is null)
        {
            return BadRequest(DocumentProblem(400, "invalid-document-version", "A valid version and PDF are required."));
        }

        var document = await repository.GetDocumentAsync(actor.TenantReference!, documentId, cancellationToken);
        if (document is null)
        {
            return NotFound();
        }

        var policy = await repository.GetEffectiveConfigurationAsync(
            actor.TenantReference!,
            "UPLOAD_POLICY",
            "default",
            cancellationToken);
        if (policy is null)
        {
            throw new DocumentRequestException(
                StatusCodes.Status503ServiceUnavailable,
                "upload-policy-unavailable",
                "A published upload policy is required.");
        }

        using var policyDocument = JsonDocument.Parse(policy.ConfigurationJson);
        var policyRoot = policyDocument.RootElement;
        var allowedTypes = policyRoot.GetProperty("allowedContentTypes")
            .EnumerateArray()
            .Select(value => value.GetString() ?? string.Empty)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var errorCode = request.File.Length > policyRoot.GetProperty("maxFileBytes").GetInt32()
            ? "file-size-exceeded"
            : !string.Equals(
                Path.GetExtension(request.File.FileName),
                ".pdf",
                StringComparison.OrdinalIgnoreCase)
              || !allowedTypes.Contains(request.File.ContentType)
                ? "unsupported-file-type"
                : request.File.Length is < 1
                    ? "empty-file"
                    : null;
        if (errorCode is not null)
        {
            return BadRequest(DocumentProblem(400, errorCode, "The document version file is invalid."));
        }

        await using var stream = request.File.OpenReadStream();
        var prefix = new byte[5];
        var prefixLength = await stream.ReadAsync(prefix, cancellationToken);
        if (prefixLength != prefix.Length || !prefix.AsSpan().SequenceEqual("%PDF-"u8))
        {
            return BadRequest(DocumentProblem(400, "invalid-pdf-content", "The document version must be a PDF."));
        }

        stream.Position = 0;
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        stream.Position = 0;
        var fileName = SanitizeFileName(request.File.FileName);
        var fingerprint = CreateRequestFingerprint(new
        {
            request.ExpectedCurrentVersion,
            document.DocumentTypeCode,
            fileName,
            hash,
            request.File.Length
        });
        var version = await repository.CreateDocumentVersionAsync(
            actor,
            documentId,
            request.ExpectedCurrentVersion,
            idempotencyKey,
            fingerprint,
            new DocumentUploadInput(
                1,
                document.DocumentTypeCode,
                fileName,
                hash,
                request.File.Length,
                request.File.ContentType,
                stream,
                null),
            cancellationToken);
        return version is null
            ? NotFound()
            : CreatedAtAction(
                nameof(GetVersion),
                new { documentId, versionNumber = version.VersionNumber },
                DocumentVersionResponse.From(version));
    }

    [HttpGet("documents/{documentId}/versions/{versionNumber:int}")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<DocumentVersionResponse>> GetVersion(
        string documentId,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var version = await repository.GetDocumentVersionAsync(
            actor.TenantReference!,
            documentId,
            versionNumber,
            cancellationToken);
        return version is null ? NotFound() : Ok(DocumentVersionResponse.From(version));
    }

    [HttpGet("documents/{documentId}/versions/{versionNumber:int}/reviews")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<ActionResult<IReadOnlyCollection<DocumentReviewDecisionRecord>>> GetReviewHistory(
        string documentId,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var version = await repository.GetDocumentVersionAsync(
            actor.TenantReference!,
            documentId,
            versionNumber,
            cancellationToken);
        if (version is null)
        {
            return NotFound();
        }

        return Ok(await repository.GetVersionReviewHistoryAsync(
            actor.TenantReference!,
            documentId,
            versionNumber,
            cancellationToken));
    }

    [HttpGet("documents/{documentId}/versions/{versionNumber:int}/content")]
    [Authorize(Policy = CorePermissions.DocumentRead)]
    public async Task<IActionResult> GetVersionContent(
        string documentId,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var version = await repository.GetDocumentVersionAsync(
            actor.TenantReference!,
            documentId,
            versionNumber,
            cancellationToken);
        if (version is null)
        {
            return NotFound();
        }

        var stream = await objectStorage.OpenReadAsync(version.PrivateObjectReference, cancellationToken);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(stream, "application/pdf", version.SanitizedFileName, enableRangeProcessing: false);
    }

    [HttpPost("documents/{documentId}/versions/{versionNumber:int}/review")]
    [Authorize(Policy = CorePermissions.DocumentReview)]
    public async Task<ActionResult<DocumentVersionResponse>> ReviewVersion(
        string documentId,
        int versionNumber,
        [FromBody] ReviewDocumentVersionRequest request,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        if (request.Decision is not ("APPROVE" or "REJECT")
            || request.Reason?.Length > 1000)
        {
            return BadRequest(DocumentProblem(400, "invalid-review-decision", "The review decision is invalid."));
        }

        var policy = await repository.GetEffectiveConfigurationAsync(
            actor.TenantReference!,
            "REVIEW_POLICY",
            "default",
            cancellationToken);
        if (policy is null)
        {
            throw new DocumentRequestException(
                StatusCodes.Status503ServiceUnavailable,
                "review-policy-unavailable",
                "A published review policy is required.");
        }

        using var policyDocument = JsonDocument.Parse(policy.ConfigurationJson);
        var policyRoot = policyDocument.RootElement;
        if (request.Decision == "REJECT"
            && policyRoot.GetProperty("reasonRequiredForRejection").GetBoolean()
            && string.IsNullOrWhiteSpace(request.Reason))
        {
            return BadRequest(DocumentProblem(
                400,
                "review-reason-required",
                "A rejection reason is required by the active policy."));
        }

        if (request.Reason?.Length > policyRoot.GetProperty("maxReasonLength").GetInt32())
        {
            return BadRequest(DocumentProblem(400, "review-reason-too-long", "The review reason is too long."));
        }

        var version = await repository.ReviewVersionAsync(
            actor,
            documentId,
            versionNumber,
            request.Decision,
            request.Reason,
            policy.ConfigVersionId,
            cancellationToken);
        return version is null ? NotFound() : Ok(DocumentVersionResponse.From(version));
    }

    private static void ValidateGroup(SaveDocumentGroupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.GroupName)
            || request.GroupName.Trim().Length > 160
            || request.Description?.Length > 1000)
        {
            throw new DocumentRequestException(
                StatusCodes.Status400BadRequest,
                "invalid-document-group",
                "The document group is invalid.");
        }
    }
}

public record SaveDocumentGroupRequest(string GroupName, string? Description);

public sealed record UpdateDocumentGroupRequest(
    string GroupName,
    string? Description,
    int ExpectedRowVersion) : SaveDocumentGroupRequest(GroupName, Description);

public sealed record ReviewDocumentVersionRequest(string Decision, string? Reason);

public sealed class CreateDocumentVersionRequest
{
    public int ExpectedCurrentVersion { get; set; }
    public IFormFile? File { get; set; }
}

public sealed record DocumentVersionResponse(
    string DocumentId,
    string DocumentVersionId,
    int VersionNumber,
    string? PredecessorVersionId,
    string Sha256,
    long ContentLength,
    string SanitizedFileName,
    string ReviewStatus,
    DateTimeOffset CreatedAtUtc)
{
    public static DocumentVersionResponse From(DocumentVersionRecord record) => new(
        record.DocumentId,
        record.DocumentVersionId,
        record.VersionNumber,
        record.PredecessorVersionId,
        record.Sha256,
        record.ContentLength,
        record.SanitizedFileName,
        record.ReviewStatus,
        record.CreatedAtUtc);
}
