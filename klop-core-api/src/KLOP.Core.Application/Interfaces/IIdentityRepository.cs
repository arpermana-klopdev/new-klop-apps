using KLOP.Core.Domain.Entities;

namespace KLOP.Core.Application.Interfaces;

public interface IIdentityRepository
{
    Task<ApiKeyCredential?> GetApiKeyByIdentifierAsync(
        string keyIdentifier,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<string>> GetEffectivePermissionsAsync(
        Guid serviceAccountId,
        CancellationToken cancellationToken);
}
