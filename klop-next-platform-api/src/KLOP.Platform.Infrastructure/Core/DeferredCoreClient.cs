using KLOP.Platform.Application.Core;
using Microsoft.Extensions.Configuration;

namespace KLOP.Platform.Infrastructure.Core;

public sealed class DeferredCoreClient : ICoreClient, IDisposable
{
    private readonly Lazy<CoreHttpClient> _client;

    public DeferredCoreClient(IConfiguration configuration)
    {
        _client = new Lazy<CoreHttpClient>(() => new CoreHttpClient(configuration));
    }

    public Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string pathAndQuery,
        CoreTenantIdentity identity,
        HttpContent? content = null,
        string? idempotencyKey = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default)
    {
        CoreHttpClient client;
        try
        {
            client = _client.Value;
        }
        catch
        {
            content?.Dispose();
            throw;
        }
        return client.SendAsync(method, pathAndQuery, identity, content, idempotencyKey, correlationId, cancellationToken);
    }

    public void Dispose()
    {
        if (_client.IsValueCreated)
        {
            _client.Value.Dispose();
        }
    }
}
