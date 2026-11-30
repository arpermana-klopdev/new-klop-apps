using KLOP.Core.Domain.Entities;

namespace KLOP.Core.Application.Interfaces;

public interface ISecurityEventWriter
{
    Task WriteAsync(SecurityEvent securityEvent, CancellationToken cancellationToken);
}
