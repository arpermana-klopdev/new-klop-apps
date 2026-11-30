using System.Data;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using KLOP.Core.Infrastructure.Configuration;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class ApplicationLogRepository(
    IDatabaseConnectionFactory connectionFactory,
    DatabaseProviderOptions providerOptions,
    SqliteNamedQueryCatalog queryCatalog) : IApplicationLogRepository
{
    public async Task InsertAsync(ApplicationLogEntry logEntry, CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.CreateConnection();
        var isSqlite = providerOptions.Provider == DatabaseProvider.Sqlite;
        object parameters = isSqlite
            ? new
            {
                LogId = logEntry.LogId.ToString("D"),
                OccurredAtUtc = logEntry.OccurredAtUtc.ToString("O"),
                logEntry.LogLevelCode,
                logEntry.ApplicationName,
                logEntry.EnvironmentCode,
                logEntry.SourceContext,
                logEntry.EventCode,
                logEntry.MessageTemplate,
                logEntry.SanitizedPropertiesJson,
                logEntry.CorrelationId,
                logEntry.TraceId,
                logEntry.RequestId,
                ServiceAccountId = logEntry.ServiceAccountId?.ToString("D"),
                logEntry.TenantReference,
                logEntry.HttpMethod,
                logEntry.RouteTemplate,
                logEntry.HttpStatusCode,
                logEntry.DurationMilliseconds,
                logEntry.SanitizedException
            }
            : logEntry;
        var command = new CommandDefinition(
            isSqlite ? queryCatalog.Get("log_ApplicationLog_Insert.sql") : "log.usp_ApplicationLog_Insert",
            parameters,
            commandType: isSqlite ? CommandType.Text : CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        await connection.ExecuteAsync(command);
    }
}
