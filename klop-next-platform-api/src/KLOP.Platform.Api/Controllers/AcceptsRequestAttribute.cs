using Microsoft.AspNetCore.Http.Metadata;

namespace KLOP.Platform.Api.Controllers;

[AttributeUsage(AttributeTargets.Method)]
public sealed class AcceptsRequestAttribute(Type requestType, string contentType = "application/json")
    : Attribute, IAcceptsMetadata
{
    public Type RequestType { get; } = requestType;
    public IReadOnlyList<string> ContentTypes { get; } = [contentType];
    public bool IsOptional => false;
}
