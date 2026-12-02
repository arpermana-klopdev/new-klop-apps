namespace KLOP.Core.Application.Abstractions.Storage;

public interface IObjectStorage
{
    string CreatePrivateReference(string tenantReference, string documentId, string documentVersionId);

    Task PutAsync(
        string privateReference,
        Stream content,
        long contentLength,
        string sha256,
        CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(string privateReference, CancellationToken cancellationToken);

    Task DeleteAsync(string privateReference, CancellationToken cancellationToken);
}
