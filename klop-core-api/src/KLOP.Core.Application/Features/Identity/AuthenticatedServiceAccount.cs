namespace KLOP.Core.Application.Features.Identity;

public sealed record AuthenticatedServiceAccount(
    Guid Id,
    string Code,
    string DisplayName,
    string AccountType,
    IReadOnlyCollection<string> Permissions);
