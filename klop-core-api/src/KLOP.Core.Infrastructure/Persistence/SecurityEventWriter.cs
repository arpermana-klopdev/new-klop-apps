using System.Data;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using KLOP.Core.Infrastructure.Configuration;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class SecurityEventWriter(
    IDatabaseConnectionFactory connectionFactory,
    DatabaseProviderOptions providerOptions,
    SqliteNamedQueryCatalog queryCatalog) : ISecurityEventWriter
{
    public async Task WriteAsync(SecurityEvent securityEvent, CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        var isSqlite = providerOptions.Provider == DatabaseProvider.Sqlite;
        object parameters = isSqlite
            ? new
            {
                SecurityEventId = securityEvent.SecurityEventId.ToString("D"),
                OccurredAtUtc = securityEvent.OccurredAtUtc.ToString("O"),
                securityEvent.EventCode,
                securityEvent.Outcome,
                ServiceAccountId = securityEvent.ServiceAccountId?.ToString("D"),
                securityEvent.KeyIdentifier,
                securityEvent.CorrelationId,
                securityEvent.RequestId
            }
            : new
            {
                securityEvent.SecurityEventId,
                securityEvent.OccurredAtUtc,
                securityEvent.EventCode,
                securityEvent.Outcome,
                securityEvent.ServiceAccountId,
                securityEvent.KeyIdentifier,
                securityEvent.CorrelationId,
                securityEvent.RequestId
            };
        var command = new CommandDefinition(
            isSqlite ? queryCatalog.Get("log_SecurityEvent_Insert.sql") : "log.usp_SecurityEvent_Insert",
            parameters,
            commandType: isSqlite ? CommandType.Text : CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        await connection.ExecuteAsync(command);
    }
}
