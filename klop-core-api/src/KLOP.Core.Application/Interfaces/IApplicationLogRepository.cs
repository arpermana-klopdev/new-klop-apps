using KLOP.Core.Domain.Entities;

namespace KLOP.Core.Application.Interfaces;

public interface IApplicationLogRepository
{
    Task InsertAsync(ApplicationLogEntry logEntry, CancellationToken cancellationToken);
}
