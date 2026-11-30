using KLOP.Core.Application.Features.Configuration;

namespace KLOP.Core.Application.Interfaces;

public interface IConfigurationRepository
{
    Task<IReadOnlyCollection<ConfigurationMetadata>> GetMetadataAsync(
        CancellationToken cancellationToken);
}
