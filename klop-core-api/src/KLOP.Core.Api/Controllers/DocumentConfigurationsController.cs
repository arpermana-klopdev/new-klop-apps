using System.Text.Json;
using KLOP.Core.Api.Authorization;
using KLOP.Core.Api.Filters;
using KLOP.Core.Application.Features.Documents;
using KLOP.Core.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Core.Api.Controllers;

[ApiController]
[Route("api/v1/document-configurations")]
[ServiceFilter(typeof(DocumentAuditActionFilter))]
[Authorize(Policy = CorePermissions.DocumentConfigurationRead)]
public sealed class DocumentConfigurationsController(IDocumentManagementRepository repository)
    : DocumentControllerBase
{
    [HttpGet("{scopeCode}/{configTypeCode}/{configKey}")]
    public async Task<ActionResult<IReadOnlyCollection<DocumentConfigurationVersion>>> GetHistory(
        string scopeCode,
        string configTypeCode,
        string configKey,
        CancellationToken cancellationToken)
    {
        var actor = GetActorContext();
        return Ok(await repository.GetConfigurationHistoryAsync(
            actor,
            scopeCode,
            configTypeCode,
            configKey,
            cancellationToken));
    }

    [HttpGet("{scopeCode}/{configTypeCode}/{configKey}/versions/{versionNumber:int}")]
    public async Task<ActionResult<DocumentConfigurationVersion>> GetVersion(
        string scopeCode,
        string configTypeCode,
        string configKey,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        var actor = GetActorContext();
        var version = await repository.GetConfigurationVersionAsync(
            actor,
            scopeCode,
            configTypeCode,
            configKey,
            versionNumber,
            cancellationToken);
        return version is null ? NotFound() : Ok(version);
    }

    [HttpPost("{scopeCode}/{configTypeCode}/{configKey}/drafts")]
    [Authorize(Policy = CorePermissions.DocumentConfigurationManage)]
    [RequestSizeLimit(64 * 1024)]
    public async Task<ActionResult<DocumentConfigurationVersion>> SaveDraft(
        string scopeCode,
        string configTypeCode,
        string configKey,
        [FromBody] SaveDocumentConfigurationDraftRequest request,
        CancellationToken cancellationToken)
    {
        var actor = GetActorContext();
        if (request.Configuration.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return BadRequest(DocumentProblem(400, "configuration-required", "Configuration content is required."));
        }

        var configurationJson = request.Configuration.GetRawText();
        if (configurationJson.Length > 60 * 1024)
        {
            return StatusCode(413, DocumentProblem(413, "configuration-too-large", "Configuration exceeds its size limit."));
        }

        var saved = await repository.SaveConfigurationDraftAsync(
            actor,
            scopeCode,
            configTypeCode,
            configKey,
            configurationJson,
            request.ExpectedDraftVersion,
            cancellationToken);
        return saved is null ? NotFound() : Ok(saved);
    }

    [HttpPost("{scopeCode}/{configTypeCode}/{configKey}/versions/{versionNumber:int}/publish")]
    [Authorize(Policy = CorePermissions.DocumentConfigurationManage)]
    public async Task<ActionResult<DocumentConfigurationVersion>> Publish(
        string scopeCode,
        string configTypeCode,
        string configKey,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        var actor = GetActorContext();
        var published = await repository.PublishConfigurationAsync(
            actor,
            scopeCode,
            configTypeCode,
            configKey,
            versionNumber,
            cancellationToken);
        return published is null ? NotFound() : Ok(published);
    }

    [HttpGet("effective/{configTypeCode}/{configKey}")]
    public async Task<ActionResult<DocumentConfigurationVersion>> GetEffective(
        string configTypeCode,
        string configKey,
        CancellationToken cancellationToken)
    {
        var actor = GetActorContext();
        if (actor.ScopeCode != "TENANT" || string.IsNullOrWhiteSpace(actor.TenantReference))
        {
            throw new DocumentRequestException(
                StatusCodes.Status403Forbidden,
                "tenant-scope-required",
                "Effective configuration requires a verified tenant identity.");
        }

        var effective = await repository.GetEffectiveConfigurationAsync(
            actor.TenantReference,
            configTypeCode,
            configKey,
            cancellationToken);
        return effective is null ? NotFound() : Ok(effective);
    }
}

public sealed record SaveDocumentConfigurationDraftRequest(
    JsonElement Configuration,
    int? ExpectedDraftVersion);
