using System.Security.Cryptography;
using System.Text.Json;
using KLOP.Core.Api.Authorization;
using KLOP.Core.Api.Filters;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.Api.Controllers;

[ApiController]
[Route("api/v1/documents")]
[ServiceFilter(typeof(DocumentAuditActionFilter))]
public sealed class DocumentUploadsController(
    IDocumentManagementRepository repository) : DocumentControllerBase
{
    [HttpPost("uploads")]
    [Authorize(Policy = CorePermissions.DocumentUpload)]
    [RequestSizeLimit(70L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 70L * 1024 * 1024)]
    public async Task<ActionResult<DocumentUploadBatchResult>> Upload(
        [FromForm] DocumentUploadRequest request,
        CancellationToken cancellationToken)
    {
        var actor = GetTenantActorContext();
        var idempotencyKey = GetIdempotencyKey();
        if (request.Files.Count is < 1 or > 10
            || request.DocumentTypeCodes.Count is not (1 or > 1)
            || (request.DocumentTypeCodes.Count != 1
                && request.DocumentTypeCodes.Count != request.Files.Count))
        {
            return BadRequest(DocumentProblem(
                StatusCodes.Status400BadRequest,
                "invalid-upload-batch",
                "The upload batch must contain 1 to 10 files and matching document types."));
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
        var maxFiles = policyRoot.GetProperty("maxFiles").GetInt32();
        var maxFileBytes = policyRoot.GetProperty("maxFileBytes").GetInt32();
        var maxBatchBytes = policyRoot.GetProperty("maxBatchBytes").GetInt32();
        var allowedTypes = policyRoot.GetProperty("allowedContentTypes")
            .EnumerateArray()
            .Select(value => value.GetString() ?? string.Empty)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (request.Files.Count > maxFiles)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, DocumentProblem(
                StatusCodes.Status413PayloadTooLarge,
                "upload-file-count-exceeded",
                "The upload exceeds the active file-count limit."));
        }

        var batchTooLarge = request.Files.Sum(file => Math.Min(file.Length, maxBatchBytes + 1L)) > maxBatchBytes;
        var inputs = new List<DocumentUploadInput>(request.Files.Count);
        var openStreams = new List<Stream>(request.Files.Count);
        try
        {
            for (var index = 0; index < request.Files.Count; index++)
            {
                var file = request.Files[index];
                var typeCode = request.DocumentTypeCodes.Count == 1
                    ? request.DocumentTypeCodes[0]
                    : request.DocumentTypeCodes[index];
                var fileName = SanitizeFileName(file.FileName);
                var errorCode = ValidateFile(file, maxFileBytes, batchTooLarge, allowedTypes);
                if (errorCode is not null)
                {
                    inputs.Add(new DocumentUploadInput(
                        index + 1,
                        typeCode,
                        fileName,
                        null,
                        file.Length,
                        file.ContentType,
                        null,
                        errorCode));
                    continue;
                }

                var stream = file.OpenReadStream();
                openStreams.Add(stream);
                var prefix = new byte[5];
                var prefixLength = await stream.ReadAsync(prefix, cancellationToken);
                if (prefixLength != prefix.Length
                    || !prefix.AsSpan().SequenceEqual("%PDF-"u8))
                {
                    inputs.Add(new DocumentUploadInput(
                        index + 1,
                        typeCode,
                        fileName,
                        null,
                        file.Length,
                        file.ContentType,
                        null,
                        "invalid-pdf-content"));
                    continue;
                }

                stream.Position = 0;
                var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
                stream.Position = 0;
                inputs.Add(new DocumentUploadInput(
                    index + 1,
                    typeCode,
                    fileName,
                    hash,
                    file.Length,
                    file.ContentType,
                    stream,
                    null));
            }

            var fingerprint = CreateRequestFingerprint(new
            {
                request.GroupId,
                items = inputs.Select(item => new
                {
                    item.ItemNumber,
                    item.DocumentTypeCode,
                    item.SanitizedFileName,
                    item.Sha256,
                    item.ContentLength,
                    item.ValidationErrorCode
                })
            });
            var result = await repository.UploadBatchAsync(
                actor,
                idempotencyKey,
                fingerprint,
                request.GroupId,
                inputs,
                cancellationToken);
            return result.IsReplay ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
        }
        finally
        {
            foreach (var stream in openStreams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    private static string? ValidateFile(
        IFormFile file,
        int maxFileBytes,
        bool batchTooLarge,
        IReadOnlySet<string> allowedTypes)
    {
        if (file.Length is < 1)
        {
            return "empty-file";
        }

        if (file.Length > maxFileBytes)
        {
            return "file-size-exceeded";
        }

        if (batchTooLarge)
        {
            return "batch-size-exceeded";
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase)
            || !allowedTypes.Contains(file.ContentType))
        {
            return "unsupported-file-type";
        }

        return null;
    }
}

public sealed class DocumentUploadRequest
{
    public List<IFormFile> Files { get; set; } = [];
    public List<string> DocumentTypeCodes { get; set; } = [];
    public string? GroupId { get; set; }
}
