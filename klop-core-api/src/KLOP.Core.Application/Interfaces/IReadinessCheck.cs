namespace KLOP.Core.Application.Interfaces;

public interface IReadinessCheck
{
    Task<bool> IsReadyAsync(CancellationToken cancellationToken);
}
