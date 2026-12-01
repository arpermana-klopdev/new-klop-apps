namespace KLOP.Core.Application.Features.Documents;

public sealed class DocumentRequestException(int statusCode, string code, string title)
    : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}
