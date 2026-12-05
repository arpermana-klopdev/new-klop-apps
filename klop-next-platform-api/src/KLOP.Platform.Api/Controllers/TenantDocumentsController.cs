using System.Globalization;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using KLOP.Platform.Application;
using KLOP.Platform.Application.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.Net.Http.Headers;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/tenants/{tenantId:long}")]
[Authorize]
[RejectDocumentIdentityOverride]
[Tags("Tenant Documents")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
public sealed class TenantDocumentsController(
    DocumentGatewayAuthorizationService authorization,
    ICoreClient core) : ControllerBase
{
    private const long BatchLimit = 70L * 1024 * 1024;
    private const long VersionLimit = 22L * 1024 * 1024;
    private static readonly SemaphoreSlim UploadSlots = new(2, 2);

    [HttpGet("documents/capabilities")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayCapabilities>), 200)]
    public async Task<IActionResult> Capabilities(long tenantId, CancellationToken cancellationToken)
    {
        try
        {
            if (ApiHelpers.Identity(HttpContext) is null)
                return Error(401, "UNAUTHORIZED", "Login required.");
            if (tenantId <= 0)
                return Error(400, "INVALID_TENANT", "Tenant ID is invalid.");
            if (await authorization.Authorize(User, tenantId, DocumentGatewayAction.Read, cancellationToken) is null)
                return Error(403, "FORBIDDEN", "Permission denied.");
            var permissions = new List<string> { "document.read" };
            foreach (var (action, permission) in new[]
            {
                (DocumentGatewayAction.Upload, "document.upload"),
                (DocumentGatewayAction.GroupManage, "document.group.manage"),
                (DocumentGatewayAction.Preview, "document.preview"),
                (DocumentGatewayAction.Review, "document.review")
            })
            {
                try
                {
                    if (await authorization.Authorize(User, tenantId, action, cancellationToken) is not null)
                        permissions.Add(permission);
                    else
                        return Error(403, "FORBIDDEN", "Permission denied.");
                }
                catch (SqlException exception) when (exception.Number == 52332) { }
            }
            return Ok(new ApiEnvelope<GatewayCapabilities>(true, new GatewayCapabilities(permissions), null, new ApiMeta(HttpContext.TraceIdentifier)));
        }
        catch (SqlException exception)
        {
            var (status, _, _) = ApiHelpers.MapSql(exception);
            return status is 401 or 403 ? Error(status, "FORBIDDEN", "Permission denied.")
                : Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
    }

    [HttpGet("documents/upload-policy")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayUploadPolicy>), 200)]
    public async Task<IActionResult> UploadPolicy(long tenantId, CancellationToken cancellationToken)
    {
        var callerCancellation = cancellationToken;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        cancellationToken = deadline.Token;
        try
        {
            if (ApiHelpers.Identity(HttpContext) is null)
                return Error(401, "UNAUTHORIZED", "Login required.");
            if (tenantId <= 0)
                return Error(400, "INVALID_TENANT", "Tenant ID is invalid.");
            var references = await authorization.Authorize(User, tenantId, DocumentGatewayAction.Upload, cancellationToken);
            if (references is null)
                return Error(403, "FORBIDDEN", "Permission denied.");
            var policy = await FetchUploadPolicy(references, cancellationToken);
            return policy is null
                ? Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.")
                : Ok(new ApiEnvelope<GatewayUploadPolicy>(true, policy, null, new ApiMeta(HttpContext.TraceIdentifier)));
        }
        catch (SqlException exception)
        {
            var (status, _, _) = ApiHelpers.MapSql(exception);
            return status is 401 or 403 ? Error(status, "FORBIDDEN", "Permission denied.")
                : Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (Exception exception) when (exception is HttpRequestException or CoreClientConfigurationException or JsonException or InvalidDataException or PayloadTooLargeException)
        {
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (OperationCanceledException) when (!callerCancellation.IsCancellationRequested)
        {
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
    }

    [HttpGet("document-types")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<GatewayDocumentType>>), 200)]
    public Task<IActionResult> Types(long tenantId, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, "/api/v1/document-types", null, false, cancellationToken);

    [HttpGet("document-groups")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<GatewayDocumentGroup>>), 200)]
    public Task<IActionResult> Groups(long tenantId, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, "/api/v1/document-groups", null, false, cancellationToken);

    [HttpPost("document-groups")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayDocumentGroup>), 201)]
    public Task<IActionResult> CreateGroup(long tenantId, [FromBody] GatewaySaveGroup request, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.GroupManage, HttpMethod.Post, "/api/v1/document-groups", JsonContent.Create(request), false, cancellationToken);

    [HttpGet("document-groups/{groupId}")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayDocumentGroup>), 200)]
    [ProducesResponseType(404)]
    public Task<IActionResult> Group(long tenantId, string groupId, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, $"/api/v1/document-groups/{Segment(groupId)}", null, false, cancellationToken);

    [HttpPut("document-groups/{groupId}")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayDocumentGroup>), 200)]
    [ProducesResponseType(404)]
    [ProducesResponseType(typeof(ProblemDetails), 409)]
    public Task<IActionResult> UpdateGroup(long tenantId, string groupId, [FromBody] GatewayUpdateGroup request, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.GroupManage, HttpMethod.Put, $"/api/v1/document-groups/{Segment(groupId)}", JsonContent.Create(request), false, cancellationToken);

    [HttpPut("document-groups/{groupId}/documents/{documentId}")]
    [ProducesResponseType(204)]
    [ProducesResponseType(404)]
    public Task<IActionResult> AddMember(long tenantId, string groupId, string documentId, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.GroupManage, HttpMethod.Put, $"/api/v1/document-groups/{Segment(groupId)}/documents/{Segment(documentId)}", null, false, cancellationToken);

    [HttpDelete("document-groups/{groupId}/documents/{documentId}")]
    [ProducesResponseType(204)]
    [ProducesResponseType(404)]
    public Task<IActionResult> RemoveMember(long tenantId, string groupId, string documentId, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.GroupManage, HttpMethod.Delete, $"/api/v1/document-groups/{Segment(groupId)}/documents/{Segment(documentId)}", null, false, cancellationToken);

    [HttpGet("documents")]
    [EndpointDescription("Returns the Core document list, optionally filtered by groupId. Search, pagination and other filters are not supported.")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<GatewayDocument>>), 200)]
    public Task<IActionResult> Documents(long tenantId, [FromQuery] string? groupId, CancellationToken cancellationToken)
    {
        if (Request.Query.Any(pair => !string.Equals(pair.Key, "groupId", StringComparison.OrdinalIgnoreCase) || pair.Value.Count != 1))
            return Task.FromResult<IActionResult>(Error(400, "INVALID_QUERY", "Only one groupId filter is supported."));
        return Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, "/api/v1/documents" +
            (groupId is null ? "" : $"?groupId={Uri.EscapeDataString(groupId)}"), null, false, cancellationToken);
    }

    [HttpPost("documents/uploads")]
    [Consumes("multipart/form-data")]
    [DisableDocumentFormValueBinding]
    [RequestSizeLimit(BatchLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = BatchLimit)]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayUploadBatch>), 201)]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayUploadBatch>), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 413)]
    public Task<IActionResult> Upload(long tenantId, [FromForm] GatewayBatchForm form,
        [FromHeader(Name = "Idempotency-Key"), Required] string? idempotencyKey, CancellationToken cancellationToken) =>
        ForwardUpload(tenantId, "/api/v1/documents/uploads", BatchLimit, idempotencyKey, cancellationToken);

    [HttpGet("documents/{documentId}")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayDocument>), 200)]
    [ProducesResponseType(404)]
    public Task<IActionResult> Document(long tenantId, string documentId, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, $"/api/v1/documents/{Segment(documentId)}", null, false, cancellationToken);

    [HttpGet("documents/{documentId}/versions")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<GatewayDocumentVersion>>), 200)]
    public Task<IActionResult> Versions(long tenantId, string documentId, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, $"/api/v1/documents/{Segment(documentId)}/versions", null, false, cancellationToken);

    [HttpPost("documents/{documentId}/versions")]
    [Consumes("multipart/form-data")]
    [DisableDocumentFormValueBinding]
    [RequestSizeLimit(VersionLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = VersionLimit)]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayDocumentVersion>), 201)]
    [ProducesResponseType(typeof(ProblemDetails), 413)]
    [ProducesResponseType(404)]
    public Task<IActionResult> CreateVersion(long tenantId, string documentId, [FromForm] GatewayVersionForm form,
        [FromHeader(Name = "Idempotency-Key"), Required] string? idempotencyKey, CancellationToken cancellationToken) =>
        ForwardUpload(tenantId, $"/api/v1/documents/{Segment(documentId)}/versions", VersionLimit, idempotencyKey, cancellationToken);

    [HttpGet("documents/{documentId}/versions/{versionNumber:int}")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayDocumentVersion>), 200)]
    [ProducesResponseType(404)]
    public Task<IActionResult> Version(long tenantId, string documentId, int versionNumber, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, VersionPath(documentId, versionNumber), null, false, cancellationToken);

    [HttpGet("documents/{documentId}/versions/{versionNumber:int}/reviews")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<GatewayReview>>), 200)]
    [ProducesResponseType(404)]
    public Task<IActionResult> Reviews(long tenantId, string documentId, int versionNumber, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Read, HttpMethod.Get, VersionPath(documentId, versionNumber) + "/reviews", null, false, cancellationToken);

    [HttpGet("documents/{documentId}/versions/{versionNumber:int}/content")]
    [ProducesResponseType(typeof(IFormFile), 200, "application/pdf")]
    [ProducesResponseType(404)]
    public Task<IActionResult> Content(long tenantId, string documentId, int versionNumber, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Preview, HttpMethod.Get, VersionPath(documentId, versionNumber) + "/content", null, false, cancellationToken);

    [HttpPost("documents/{documentId}/versions/{versionNumber:int}/review")]
    [ProducesResponseType(typeof(ApiEnvelope<GatewayDocumentVersion>), 200)]
    [ProducesResponseType(404)]
    [ProducesResponseType(typeof(ProblemDetails), 409)]
    public Task<IActionResult> Review(long tenantId, string documentId, int versionNumber,
        [FromBody] GatewayReviewRequest request, CancellationToken cancellationToken) =>
        Forward(tenantId, DocumentGatewayAction.Review, HttpMethod.Post, VersionPath(documentId, versionNumber) + "/review", JsonContent.Create(request), false, cancellationToken);

    private async Task<IActionResult> ForwardUpload(long tenantId, string path, long limit, string? idempotencyKey, CancellationToken cancellationToken,
        [CallerMemberName] string caller = "")
    {
        var callerCancellation = cancellationToken;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        cancellationToken = deadline.Token;
        if (Request.ContentLength > limit)
            return Error(413, "UPLOAD_TOO_LARGE", "The upload exceeds the request limit.");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128 ||
            Request.Headers["Idempotency-Key"].Count != 1)
            return Error(400, "INVALID_IDEMPOTENCY_KEY", "A valid Idempotency-Key header is required.");
        if (!System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(Request.ContentType, out var mediaType) ||
            !string.Equals(mediaType.MediaType, "multipart/form-data", StringComparison.OrdinalIgnoreCase) ||
            !mediaType.Parameters.Any(p => string.Equals(p.Name, "boundary", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(p.Value?.Trim('"'))))
            return Error(400, "INVALID_MULTIPART", "A multipart request with a boundary is required.");

        if (!await UploadSlots.WaitAsync(0, cancellationToken))
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        try
        {
            if (ApiHelpers.Identity(HttpContext) is null)
                return Error(401, "UNAUTHORIZED", "Login required.");
            if (tenantId <= 0 || !SafeCorePath(path))
                return Error(400, "INVALID_REQUEST", "The document request is invalid.");
            var references = await authorization.Authorize(User, tenantId, DocumentGatewayAction.Upload, cancellationToken);
            if (references is null)
                return Error(403, "FORBIDDEN", "Permission denied.");
            var policy = await FetchUploadPolicy(references, cancellationToken);
            if (policy is null)
                return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
            var boundary = mediaType.Parameters.First(p => string.Equals(p.Name, "boundary", StringComparison.OrdinalIgnoreCase)).Value!.Trim('"');
            if (boundary.Length > 70)
                return Error(400, "INVALID_MULTIPART", "The multipart boundary is invalid.");
            var multipart = await ReadUpload(boundary, limit, policy, caller == nameof(CreateVersion), cancellationToken);
            if (multipart is null)
                return Error(400, "INVALID_UPLOAD", "The document upload is invalid.");
            return await Forward(tenantId, DocumentGatewayAction.Upload, HttpMethod.Post, path, multipart, true, cancellationToken, idempotencyKey, caller);
        }
        catch (SqlException exception)
        {
            var (status, _, _) = ApiHelpers.MapSql(exception);
            return status is 401 or 403 ? Error(status, "FORBIDDEN", "Permission denied.")
                : Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (Exception exception) when (exception is HttpRequestException or CoreClientConfigurationException or JsonException)
        {
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (OperationCanceledException) when (!callerCancellation.IsCancellationRequested)
        {
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (PayloadTooLargeException)
        {
            return Error(413, "UPLOAD_TOO_LARGE", "The upload exceeds the request limit.");
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException or ArgumentException)
        {
            return Error(400, "INVALID_UPLOAD", "The document upload is invalid.");
        }
        finally
        {
            UploadSlots.Release();
        }
    }

    private async Task<GatewayUploadPolicy?> FetchUploadPolicy(DocumentGatewayReferences references, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        cancellationToken = deadline.Token;
        using var response = await core.SendAsync(HttpMethod.Get, "/api/v1/document-configurations/effective/UPLOAD_POLICY/default",
            new CoreTenantIdentity(references.ActorReference, references.TenantReference),
            correlationId: ApiHelpers.Correlation(HttpContext).ToString("D"), cancellationToken: cancellationToken);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 64 * 1024)
            return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var limited = new LimitedReadStream(stream, 64 * 1024);
        var configuration = await JsonSerializer.DeserializeAsync<CoreEffectiveConfiguration>(limited,
            new JsonSerializerOptions(JsonSerializerDefaults.Web), cancellationToken);
        if (configuration?.ConfigurationJson is null || configuration.StatusCode != "PUBLISHED")
            return null;
        var policy = JsonSerializer.Deserialize<GatewayUploadPolicy>(configuration.ConfigurationJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return policy is { MaxFiles: >= 1 and <= 10, MaxFileBytes: >= 1 and <= 20 * 1024 * 1024,
                   MaxBatchBytes: >= 1 and <= 64 * 1024 * 1024, AllowedContentTypes: ["application/pdf"] } &&
               policy.MaxBatchBytes >= policy.MaxFileBytes ? policy : null;
    }

    private async Task<MultipartFormDataContent?> ReadUpload(string boundary, long limit,
        GatewayUploadPolicy policy, bool version, CancellationToken cancellationToken)
    {
        var result = new MultipartFormDataContent();
        try
        {
            var reader = new MultipartReader(boundary, new LimitedReadStream(Request.Body, limit))
            {
                HeadersCountLimit = 8,
                HeadersLengthLimit = 8192
            };
            var fileCount = 0;
            var typeCount = 0;
            var expectedCount = 0;
            var groupCount = 0;
            long total = 0;
            MultipartSection? section;
            while ((section = await reader.ReadNextSectionAsync(cancellationToken)) is not null)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ||
                    !disposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase))
                    return null;
                var name = HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                var fileName = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                var isFile = fileName is not null;
                if (isFile)
                {
                    if (!string.Equals(name, version ? "File" : "Files", StringComparison.OrdinalIgnoreCase))
                        return null;
                    if (++fileCount > (version ? 1 : policy.MaxFiles))
                        throw new PayloadTooLargeException();
                    using var data = new MemoryStream();
                    await new LimitedReadStream(section.Body, limit - total).CopyToAsync(data, cancellationToken);
                    total += data.Length;
                    var file = new ByteArrayContent(data.GetBuffer(), 0, (int)data.Length);
                    if (!string.IsNullOrEmpty(section.ContentType) &&
                        System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(section.ContentType, out var fileContentType))
                        file.Headers.ContentType = fileContentType;
                    result.Add(file, version ? "File" : "Files", fileName!);
                }
                else
                {
                    string normalizedName;
                    if (string.Equals(name, "DocumentTypeCodes", StringComparison.OrdinalIgnoreCase) && !version && ++typeCount <= policy.MaxFiles)
                        normalizedName = "DocumentTypeCodes";
                    else if (string.Equals(name, "GroupId", StringComparison.OrdinalIgnoreCase) && !version && ++groupCount == 1)
                        normalizedName = "GroupId";
                    else if (string.Equals(name, "ExpectedCurrentVersion", StringComparison.OrdinalIgnoreCase) && version && ++expectedCount == 1)
                        normalizedName = "ExpectedCurrentVersion";
                    else return null;
                    using var data = new MemoryStream();
                    await new LimitedReadStream(section.Body, 4096).CopyToAsync(data, cancellationToken);
                    result.Add(new ByteArrayContent(data.ToArray()), normalizedName);
                }
            }
            if (fileCount == 0 || (version ? expectedCount != 1 : typeCount != 1 && typeCount != fileCount))
                return null;
            var completed = result;
            result = null!;
            return completed;
        }
        finally
        {
            result?.Dispose();
        }
    }

    private async Task<IActionResult> Forward(long tenantId, DocumentGatewayAction action, HttpMethod method,
        string path, HttpContent? content, bool upload, CancellationToken cancellationToken, string? idempotencyKey = null,
        [CallerMemberName] string caller = "")
    {
        var callerCancellation = cancellationToken;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        cancellationToken = deadline.Token;
        try
        {
            if (ApiHelpers.Identity(HttpContext) is null)
                return Error(401, "UNAUTHORIZED", "Login required.");
            if (tenantId <= 0)
                return Error(400, "INVALID_TENANT", "Tenant ID is invalid.");
            if (!SafeCorePath(path))
                return Error(400, "INVALID_DOCUMENT_ID", "A document identifier is invalid.");

            var references = await authorization.Authorize(User, tenantId, action, cancellationToken);
            if (references is null)
                return Error(403, "FORBIDDEN", "Permission denied.");

            var identity = new CoreTenantIdentity(references.ActorReference, references.TenantReference);
            var correlationId = ApiHelpers.Correlation(HttpContext).ToString("D", CultureInfo.InvariantCulture);
            using var response = await core.SendAsync(method, path, identity, content, idempotencyKey, correlationId, cancellationToken);
            content = null;
            deadline.CancelAfter(Timeout.InfiniteTimeSpan);
            cancellationToken = callerCancellation;
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                if (status is not (400 or 404 or 409 or 413 or 422))
                    status = 503;
                return Error(status, status switch
                {
                    400 => "INVALID_REQUEST",
                    404 => "NOT_FOUND",
                    409 => "CONFLICT",
                    413 => "UPLOAD_TOO_LARGE",
                    422 => "INVALID_REQUEST",
                    _ => "DOCUMENT_SERVICE_UNAVAILABLE"
                }, "The document request could not be completed.");
            }
            Response.StatusCode = (int)response.StatusCode;
            Response.Headers.CacheControl = "private, no-store";
            Response.Headers.XContentTypeOptions = "nosniff";
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
                return new EmptyResult();
            if (caller == nameof(Content))
            {
                const long pdfLimit = 22L * 1024 * 1024;
                if (response.Content.Headers.ContentLength > pdfLimit ||
                    !string.Equals(response.Content.Headers.ContentType?.MediaType, "application/pdf", StringComparison.OrdinalIgnoreCase))
                    return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
                Response.ContentType = "application/pdf";
                await using var pdf = await response.Content.ReadAsStreamAsync(cancellationToken);
                await new LimitedReadStream(new TimedReadStream(pdf), pdfLimit).CopyToAsync(Response.Body, cancellationToken);
                return new EmptyResult();
            }
            const int jsonLimit = 2 * 1024 * 1024;
            if (response.Content.Headers.ContentLength > jsonLimit)
                return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
            var responseType = ResponseType(caller);
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var limited = new LimitedReadStream(new TimedReadStream(body), jsonLimit);
            var result = await JsonSerializer.DeserializeAsync(limited, responseType,
                new JsonSerializerOptions(JsonSerializerDefaults.Web), cancellationToken);
            if (result is null)
                return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
            if (caller == nameof(Types) && result is GatewayDocumentType[] types)
                result = types.Where(type => type.IsActive).ToArray();
            if (caller == nameof(CreateGroup) && result is GatewayDocumentGroup group &&
                SafeCorePath($"/api/v1/document-groups/{Segment(group.GroupId)}"))
                Response.Headers.Location = $"/api/v1/tenants/{tenantId}/document-groups/{Segment(group.GroupId)}";
            if (caller == nameof(CreateVersion) && result is GatewayDocumentVersion created &&
                created.VersionNumber > 0 && SafeCorePath(VersionPath(created.DocumentId, created.VersionNumber)))
                Response.Headers.Location = $"/api/v1/tenants/{tenantId}/documents/{Segment(created.DocumentId)}/versions/{created.VersionNumber.ToString(CultureInfo.InvariantCulture)}";
            Response.ContentType = "application/json";
            var envelopeType = typeof(ApiEnvelope<>).MakeGenericType(responseType);
            var envelope = Activator.CreateInstance(envelopeType, true, result, null, new ApiMeta(HttpContext.TraceIdentifier));
            await JsonSerializer.SerializeAsync(Response.Body, envelope, envelopeType,
                new JsonSerializerOptions(JsonSerializerDefaults.Web), cancellationToken);
            return new EmptyResult();
        }
        catch (SqlException exception)
        {
            var (status, _, _) = ApiHelpers.MapSql(exception);
            return status is 401 or 403
                ? Error(status, status == 401 ? "UNAUTHORIZED" : "FORBIDDEN", "Permission denied.")
                : Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (CoreClientConfigurationException)
        {
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (HttpRequestException)
        {
            if (Response.HasStarted) { HttpContext.Abort(); return new EmptyResult(); }
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (OperationCanceledException) when (!callerCancellation.IsCancellationRequested)
        {
            if (Response.HasStarted) { HttpContext.Abort(); return new EmptyResult(); }
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or PayloadTooLargeException or IOException)
        {
            if (Response.HasStarted) { HttpContext.Abort(); return new EmptyResult(); }
            return Error(503, "DOCUMENT_SERVICE_UNAVAILABLE", "The document service is unavailable.");
        }
        finally
        {
            content?.Dispose();
        }
    }

    private ObjectResult Error(int status, string code, string message)
    {
        var problem = new ProblemDetails { Type = "about:blank", Status = status, Title = code, Detail = message };
        problem.Extensions["success"] = false;
        problem.Extensions["error"] = new ApiError(code, message);
        problem.Extensions["meta"] = new ApiMeta(HttpContext.TraceIdentifier);
        return new ObjectResult(problem) { StatusCode = status };
    }

    private static string Segment(string value) =>
        value is "." or ".." ? Uri.EscapeDataString(value).Replace(".", "%2E", StringComparison.Ordinal) : Uri.EscapeDataString(value);

    private static string VersionPath(string documentId, int versionNumber) =>
        $"/api/v1/documents/{Segment(documentId)}/versions/{versionNumber.ToString(CultureInfo.InvariantCulture)}";

    private static bool SafeCorePath(string path)
    {
        var parts = path.Split('?', 2);
        static bool Safe(string value) => value.Length is > 0 and <= 128 &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
        var segments = parts[0].Split('/').Skip(1).ToArray();
        if (!segments.All(Safe)) return false;
        var versions = Array.IndexOf(segments, "versions");
        if (versions >= 0 && versions + 1 < segments.Length &&
            (!int.TryParse(segments[versions + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1))
            return false;
        return parts.Length == 1 || parts[1].StartsWith("groupId=", StringComparison.Ordinal) &&
            Safe(parts[1]["groupId=".Length..]);
    }

    private static Type ResponseType(string caller) => caller switch
    {
        nameof(Types) => typeof(GatewayDocumentType[]),
        nameof(Groups) => typeof(GatewayDocumentGroup[]),
        nameof(CreateGroup) or nameof(Group) or nameof(UpdateGroup) => typeof(GatewayDocumentGroup),
        nameof(Documents) => typeof(GatewayDocument[]),
        nameof(Document) => typeof(GatewayDocument),
        nameof(Upload) => typeof(GatewayUploadBatch),
        nameof(Versions) => typeof(GatewayDocumentVersion[]),
        nameof(CreateVersion) or nameof(Version) or nameof(Review) => typeof(GatewayDocumentVersion),
        nameof(Reviews) => typeof(GatewayReview[]),
        _ => throw new InvalidOperationException("Unsupported document response.")
    };
}

public sealed record GatewaySaveGroup(string GroupName, string? Description);
public sealed record GatewayUpdateGroup(string GroupName, string? Description, int ExpectedRowVersion);
public sealed record GatewayReviewRequest(string Decision, string? Reason);
public sealed record GatewayDocumentType(string Code, string DisplayName, bool IsActive);
public sealed record GatewayDocumentGroup(string GroupId, string GroupName, string? Description, int DocumentCount, int RowVersion, DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc);
public sealed record GatewayDocument(string DocumentId, string DocumentTypeCode, string Sha256, long ContentLength, int CurrentVersionNumber, string CurrentReviewStatus, int VersionCount, string SanitizedFileName, DateTimeOffset CreatedAtUtc);
public sealed record GatewayDocumentVersion(string DocumentId, string DocumentVersionId, int VersionNumber, string? PredecessorVersionId, string Sha256, long ContentLength, string SanitizedFileName, string ReviewStatus, DateTimeOffset CreatedAtUtc);
public sealed record GatewayReview(string ReviewDecisionId, string DocumentId, string DocumentVersionId, string DecisionCode, string ActorReference, string? Reason, string PolicyVersionId, DateTimeOffset OccurredAtUtc);
public sealed record GatewayUploadItem(int ItemNumber, string StatusCode, string? ResultCode, string? DocumentId, int? VersionNumber);
public sealed record GatewayUploadBatch(string UploadBatchId, string StatusCode, bool IsReplay, IReadOnlyList<GatewayUploadItem> Items);
public sealed record GatewayCapabilities(IReadOnlyList<string> Permissions);
public sealed record GatewayUploadPolicy(int MaxFiles, int MaxFileBytes, int MaxBatchBytes, IReadOnlyList<string> AllowedContentTypes);
internal sealed record CoreEffectiveConfiguration(string? ConfigurationJson, string? StatusCode);

[ModelBinder(BinderType = typeof(StreamingFormModelBinder))]
public sealed class GatewayBatchForm
{
    public List<IFormFile> Files { get; set; } = [];
    public List<string> DocumentTypeCodes { get; set; } = [];
    public string? GroupId { get; set; }
}

[ModelBinder(BinderType = typeof(StreamingFormModelBinder))]
public sealed class GatewayVersionForm
{
    public int ExpectedCurrentVersion { get; set; }
    public IFormFile? File { get; set; }
}

public sealed class StreamingFormModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        bindingContext.Result = ModelBindingResult.Success(Activator.CreateInstance(bindingContext.ModelType));
        return Task.CompletedTask;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class DisableDocumentFormValueBindingAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        context.ValueProviderFactories.RemoveType<FormValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<FormFileValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<JQueryFormValueProviderFactory>();
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class RejectDocumentIdentityOverrideAttribute : Attribute, IResourceFilter
{
    private static readonly string[] ProhibitedHeaders =
    [
        "X-API-Key", "X-Klop-Platform-Identity", "X-Platform-Identity",
        "X-Actor-Reference", "X-Tenant-Reference", "X-Klop-Actor-Reference",
        "X-Klop-Tenant-Reference", "X-Actor-Id", "X-Tenant-Id"
    ];

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        context.HttpContext.Response.Headers.CacheControl = "private, no-store";
        context.HttpContext.Response.Headers.XContentTypeOptions = "nosniff";
        if (!ProhibitedHeaders.Any(context.HttpContext.Request.Headers.ContainsKey) &&
            !context.HttpContext.Request.Headers.Keys.Any(IsIdentityHeader))
            return;
        var problem = new ProblemDetails
        {
            Type = "about:blank",
            Status = 400,
            Title = "INVALID_REQUEST",
            Detail = "Identity override headers are not permitted."
        };
        problem.Extensions["success"] = false;
        problem.Extensions["error"] = new ApiError("INVALID_REQUEST", problem.Detail);
        problem.Extensions["meta"] = new ApiMeta(context.HttpContext.TraceIdentifier);
        context.Result = new ObjectResult(problem) { StatusCode = 400 };
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }

    private static bool IsIdentityHeader(string name) =>
        name.StartsWith("X-", StringComparison.OrdinalIgnoreCase) &&
        new[] { "actor", "tenant", "identity", "assertion", "service-account", "user-id" }
            .Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));
}

internal sealed class LimitedReadStream(Stream source, long limit) : Stream
{
    private long _read;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) => Count(source.Read(buffer, offset, Math.Min(count, Remaining())));
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Count(await source.ReadAsync(buffer[..Math.Min(buffer.Length, Remaining())], cancellationToken));
    private int Remaining() => (int)Math.Min(int.MaxValue, Math.Max(1, limit - _read + 1));
    private int Count(int count)
    {
        _read += count;
        if (_read > limit) throw new PayloadTooLargeException();
        return count;
    }
}

internal sealed class PayloadTooLargeException : Exception;

internal sealed class TimedReadStream(Stream source) : Stream
{
    private TimeSpan _remainingReadTime = TimeSpan.FromMinutes(2);
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_remainingReadTime <= TimeSpan.Zero)
            throw new OperationCanceledException(timeout.Token);
        timeout.CancelAfter(_remainingReadTime < TimeSpan.FromSeconds(30) ? _remainingReadTime : TimeSpan.FromSeconds(30));
        var timer = Stopwatch.StartNew();
        try
        {
            return await source.ReadAsync(buffer, timeout.Token);
        }
        finally
        {
            _remainingReadTime -= timer.Elapsed;
        }
    }
}
