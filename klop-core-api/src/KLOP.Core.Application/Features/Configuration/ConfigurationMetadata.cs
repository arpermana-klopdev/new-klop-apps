namespace KLOP.Core.Application.Features.Configuration;

public sealed record ConfigurationMetadata(
    string Key,
    string Category,
    string ValueType,
    bool Sensitive,
    bool Editable,
    bool RequiresRestart,
    int Version);
