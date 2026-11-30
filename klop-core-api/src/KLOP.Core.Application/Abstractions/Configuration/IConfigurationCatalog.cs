using KLOP.Core.Application.Features.Configuration;

namespace KLOP.Core.Application.Abstractions.Configuration;

public interface IConfigurationCatalog
{
    Task<IReadOnlyCollection<ConfigurationMetadata>> GetMetadataAsync(
        CancellationToken cancellationToken);
}
