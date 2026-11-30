using KLOP.Core.Application.Features.Identity;

namespace KLOP.Core.Application.Abstractions.Security;

public interface IApiKeyAuthenticator
{
    Task<AuthenticatedServiceAccount?> AuthenticateAsync(
        string presentedKey,
        CancellationToken cancellationToken);
}
