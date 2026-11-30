using KLOP.Core.Domain.Entities;

namespace KLOP.Core.Api.Logging;

public interface IOperationalLogSink
{
    bool TryWrite(ApplicationLogEntry logEntry);
}
