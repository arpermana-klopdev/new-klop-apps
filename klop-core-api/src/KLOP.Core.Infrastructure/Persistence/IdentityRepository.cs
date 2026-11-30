using System.Data;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using KLOP.Core.Infrastructure.Configuration;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class IdentityRepository(
    IDatabaseConnectionFactory connectionFactory,
    DatabaseProviderOptions providerOptions,
    SqliteNamedQueryCatalog queryCatalog) : IIdentityRepository
{
    public async Task<ApiKeyCredential?> GetApiKeyByIdentifierAsync(
        string keyIdentifier,
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        var isSqlite = providerOptions.Provider == DatabaseProvider.Sqlite;
        var command = new CommandDefinition(
            isSqlite ? queryCatalog.Get("iam_ApiKey_GetByIdentifier.sql") : "iam.usp_ApiKey_GetByIdentifier",
            new { KeyIdentifier = keyIdentifier },
            commandType: isSqlite ? CommandType.Text : CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<ApiKeyRow>(command);
        if (row is null)
        {
            return null;
        }

        return new ApiKeyCredential(
            row.KeyIdentifier,
            row.KeyHash,
            Guid.Parse(row.ServiceAccountId.ToString()!),
            row.AccountCode,
            row.DisplayName,
            row.AccountTypeCode,
            row.IsActive,
            ParseTimestamp(row.ExpiresAtUtc),
            ParseTimestamp(row.RevokedAtUtc));
    }

    public async Task<IReadOnlyCollection<string>> GetEffectivePermissionsAsync(
        Guid serviceAccountId,
        CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        var isSqlite = providerOptions.Provider == DatabaseProvider.Sqlite;
        object parameters = isSqlite
            ? new { ServiceAccountId = serviceAccountId.ToString("D") }
            : new { ServiceAccountId = serviceAccountId };
        var command = new CommandDefinition(
            isSqlite ? queryCatalog.Get("iam_Permission_GetEffective.sql") : "iam.usp_Permission_GetEffective",
            parameters,
            commandType: isSqlite ? CommandType.Text : CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        var permissions = await connection.QueryAsync<string>(command);
        return permissions.ToArray();
    }

    private static DateTimeOffset? ParseTimestamp(string? value) =>
        string.IsNullOrEmpty(value)
            ? null
            : DateTimeOffset.Parse(
                value,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal).ToUniversalTime();

    private sealed class ApiKeyRow
    {
        public required string KeyIdentifier { get; init; }
        public required byte[] KeyHash { get; init; }
        public required object ServiceAccountId { get; init; }
        public required string AccountCode { get; init; }
        public required string DisplayName { get; init; }
        public required string AccountTypeCode { get; init; }
        public bool IsActive { get; init; }
        public string? ExpiresAtUtc { get; init; }
        public string? RevokedAtUtc { get; init; }
    }
}
