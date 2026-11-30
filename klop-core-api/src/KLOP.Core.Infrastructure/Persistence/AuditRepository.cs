using System.Data;
using Dapper;
using KLOP.Core.Application.Abstractions.Persistence;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;
using KLOP.Core.Infrastructure.Configuration;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class AuditRepository(
    DatabaseProviderOptions providerOptions,
    SqliteNamedQueryCatalog queryCatalog) : IAuditRepository
{
    public async Task InsertAsync(
        AuditEvent auditEvent,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken)
    {
        var isSqlite = providerOptions.Provider == DatabaseProvider.Sqlite;
        object parameters = isSqlite
            ? new
            {
                AuditEventId = auditEvent.AuditEventId.ToString("D"),
                OccurredAtUtc = auditEvent.OccurredAtUtc.ToString("O"),
                ActorServiceAccountId = auditEvent.ActorServiceAccountId.ToString("D"),
                auditEvent.PlatformUserReference,
                auditEvent.TenantReference,
                auditEvent.ActionCode,
                auditEvent.EntityType,
                auditEvent.EntityIdentifier,
                auditEvent.MetadataJson,
                auditEvent.CorrelationId,
                auditEvent.Outcome
            }
            : new
            {
                auditEvent.AuditEventId,
                auditEvent.OccurredAtUtc,
                auditEvent.ActorServiceAccountId,
                auditEvent.PlatformUserReference,
                auditEvent.TenantReference,
                auditEvent.ActionCode,
                auditEvent.EntityType,
                auditEvent.EntityIdentifier,
                auditEvent.MetadataJson,
                auditEvent.CorrelationId,
                auditEvent.Outcome
            };
        var command = new CommandDefinition(
            isSqlite ? queryCatalog.Get("aud_AuditEvent_Insert.sql") : "aud.usp_AuditEvent_Insert",
            parameters,
            transaction.Transaction,
            commandType: isSqlite ? CommandType.Text : CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        await transaction.Connection.ExecuteAsync(command);
    }
}
