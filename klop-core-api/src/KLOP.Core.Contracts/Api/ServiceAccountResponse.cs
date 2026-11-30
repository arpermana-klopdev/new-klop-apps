namespace KLOP.Core.Contracts.Api;

public sealed record ServiceAccountResponse(
    Guid Id,
    string Code,
    string DisplayName,
    string AccountType);
