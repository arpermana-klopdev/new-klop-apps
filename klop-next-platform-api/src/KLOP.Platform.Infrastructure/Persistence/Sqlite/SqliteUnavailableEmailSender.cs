using KLOP.Platform.Application;

namespace KLOP.Platform.Infrastructure;

public sealed class SqliteUnavailableEmailSender : IVerificationEmailSender
{
    public Task Send(string email, long userId, string token, Guid correlationId,
        CancellationToken cancellationToken) =>
        Task.FromException(new PlatformFeatureUnavailableException());
}
