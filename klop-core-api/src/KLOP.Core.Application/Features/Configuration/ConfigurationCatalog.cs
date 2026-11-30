using KLOP.Core.Application.Abstractions.Configuration;
using KLOP.Core.Application.Interfaces;

namespace KLOP.Core.Application.Features.Configuration;

public sealed class ConfigurationCatalog(IConfigurationRepository repository) : IConfigurationCatalog
{
    public Task<IReadOnlyCollection<ConfigurationMetadata>> GetMetadataAsync(
        CancellationToken cancellationToken) =>
        repository.GetMetadataAsync(cancellationToken);
}
