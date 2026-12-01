using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace KLOP.Platform.Api;

internal sealed class LegalDocumentUploadOperationTransformer : IOpenApiOperationTransformer
{
    public async Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(context.Description.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(context.Description.RelativePath?.Trim('/'),
                "api/v1/platform/legal-documents", StringComparison.Ordinal))
            return;

        var schema = await context.GetOrCreateSchemaAsync(
            typeof(LegalDocumentDraftUploadOpenApiRequest), cancellationToken: cancellationToken);
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["multipart/form-data"] = new() { Schema = schema }
            }
        };
    }
}

internal sealed class LegalDocumentDraftUploadOpenApiRequest
{
    public Guid? LegalDocumentId { get; init; }

    [Required]
    [MaxLength(300)]
    public string Title { get; init; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string VersionIdentifier { get; init; } = string.Empty;

    [Required]
    public DateTimeOffset EffectiveAtUtc { get; init; }

    [Required]
    [MinLength(1)]
    public IReadOnlyList<string> RegistrationTypes { get; init; } = [];

    [Required]
    public IFormFile File { get; init; } = null!;
}
