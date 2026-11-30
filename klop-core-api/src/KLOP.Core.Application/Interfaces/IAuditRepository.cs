using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Domain.Entities;

namespace KLOP.Core.Application.Interfaces;

public interface IAuditRepository
{
    Task InsertAsync(
        AuditEvent auditEvent,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken);
}
