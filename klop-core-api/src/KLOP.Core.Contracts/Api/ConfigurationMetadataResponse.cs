namespace KLOP.Core.Contracts.Api;

public sealed record ConfigurationMetadataResponse(
    string Key,
    string Category,
    string ValueType,
    bool Sensitive,
    bool Editable,
    bool RequiresRestart,
    int Version);
