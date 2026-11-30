using KLOP.Core.Domain.Entities;

namespace KLOP.Core.Api.Logging;

public sealed class DisabledOperationalLogSink : IOperationalLogSink
{
    public bool TryWrite(ApplicationLogEntry logEntry) => false;
}
