using System.Text.Json;

namespace KLOP.Core.Application.Features.Documents;

public static class DocumentConfigurationValidator
{
    private static readonly HashSet<string> DocumentTypeCodes = new(
        [
            "INVOICE",
            "BILL_OF_LADING",
            "INSURANCE",
            "PACKING_LIST",
            "CERTIFICATE_OF_ORIGIN",
            "CUSTOMS_BILLING",
            "CUSTOMS_PAYMENT",
            "IMPORT_DECLARATION",
            "PURCHASE_ORDER",
            "PAYMENT_SLIP"
        ],
        StringComparer.Ordinal);

    public static DocumentConfigurationValidation Validate(
        string configTypeCode,
        string configKey,
        string configurationJson)
    {
        try
        {
            using var document = JsonDocument.Parse(configurationJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 16
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Invalid("Configuration must be a JSON object.");
            }

            var errors = configTypeCode switch
            {
                "MASTER_DATA" => ValidateMasterData(configKey, document.RootElement),
                "UPLOAD_POLICY" => ValidateUploadPolicy(configKey, document.RootElement),
                "REVIEW_POLICY" => ValidateReviewPolicy(configKey, document.RootElement),
                _ => ["Configuration type is not supported."]
            };
            return new DocumentConfigurationValidation(errors.Count == 0, errors);
        }
        catch (JsonException)
        {
            return Invalid("Configuration must contain valid bounded JSON.");
        }
    }

    private static IReadOnlyCollection<string> ValidateMasterData(string key, JsonElement root)
    {
        if (key != "document-types"
            || !HasOnlyProperties(root, "items")
            || !root.TryGetProperty("items", out var items)
            || items.ValueKind != JsonValueKind.Array
            || items.GetArrayLength() != DocumentTypeCodes.Count)
        {
            return ["Master data must define the fixed document-types catalog."];
        }

        var codes = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !HasOnlyProperties(item, "code", "displayName", "isActive")
                || !TryString(item, "code", out var code)
                || !DocumentTypeCodes.Contains(code)
                || !codes.Add(code)
                || !TryString(item, "displayName", out var name)
                || name.Length > 100
                || !names.Add(name)
                || !item.TryGetProperty("isActive", out var active)
                || active.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return ["Document type entries must use the fixed unique codes and valid display names."];
            }
        }

        return codes.SetEquals(DocumentTypeCodes)
            ? []
            : ["The document type catalog cannot add or remove fixed type codes."];
    }

    private static IReadOnlyCollection<string> ValidateUploadPolicy(string key, JsonElement root)
    {
        if (key != "default"
            || !HasOnlyProperties(root, "maxFiles", "maxFileBytes", "maxBatchBytes", "allowedContentTypes")
            || !TryInt32(root, "maxFiles", out var maxFiles)
            || maxFiles is < 1 or > 10
            || !TryInt32(root, "maxFileBytes", out var maxFileBytes)
            || maxFileBytes is < 1 or > 20 * 1024 * 1024
            || !TryInt32(root, "maxBatchBytes", out var maxBatchBytes)
            || maxBatchBytes < maxFileBytes
            || maxBatchBytes > 64 * 1024 * 1024
            || !root.TryGetProperty("allowedContentTypes", out var contentTypes)
            || contentTypes.ValueKind != JsonValueKind.Array
            || contentTypes.GetArrayLength() != 1
            || contentTypes[0].GetString() != "application/pdf")
        {
            return ["Upload policy must stay within the bounded PDF-only limits."];
        }

        return [];
    }

    private static IReadOnlyCollection<string> ValidateReviewPolicy(string key, JsonElement root)
    {
        if (key != "default"
            || !HasOnlyProperties(root, "reasonRequiredForRejection", "maxReasonLength")
            || !root.TryGetProperty("reasonRequiredForRejection", out var required)
            || required.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !TryInt32(root, "maxReasonLength", out var maxLength)
            || maxLength is < 1 or > 1000)
        {
            return ["Review policy must define a bounded rejection reason requirement."];
        }

        return [];
    }

    private static bool HasOnlyProperties(JsonElement element, params string[] allowed)
    {
        var names = new HashSet<string>(allowed, StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Contains(property.Name) || !found.Add(property.Name))
            {
                return false;
            }
        }

        return found.SetEquals(names);
    }

    private static bool TryString(JsonElement element, string propertyName, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(property.GetString()))
        {
            return false;
        }

        value = property.GetString()!;
        return true;
    }

    private static bool TryInt32(JsonElement element, string propertyName, out int value)
    {
        value = default;
        return element.TryGetProperty(propertyName, out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out value);
    }

    private static DocumentConfigurationValidation Invalid(string message) => new(false, [message]);
}
