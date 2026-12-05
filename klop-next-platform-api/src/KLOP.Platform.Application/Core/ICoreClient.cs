namespace KLOP.Platform.Application.Core;

public sealed record CoreTenantIdentity(string ActorReference, string TenantReference);

public interface ICoreClient
{
    // The caller disposes the response; ownership of request content transfers to the client.
    Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string pathAndQuery,
        CoreTenantIdentity identity,
        HttpContent? content = null,
        string? idempotencyKey = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default);
}

public sealed class CoreClientConfigurationException : Exception
{
    public CoreClientConfigurationException() : base("Core client configuration is invalid or incomplete.") { }
}
