# SQLite named query / SQL Server Stored Procedure mapping

| Logical operation | SQLite named query | SQL Server procedure |
|---|---|---|
| Get API key metadata | `iam_ApiKey_GetByIdentifier.sql` | `iam.usp_ApiKey_GetByIdentifier` |
| Provision local API key | `iam_ApiKey_Provision.sql` | `iam.usp_ApiKey_Provision` (proposal) |
| Get active service account | `iam_ServiceAccount_GetActiveByCode.sql` | `iam.usp_ServiceAccount_GetByCode` |
| Get effective permissions | `iam_Permission_GetEffective.sql` | `iam.usp_Permission_GetEffective` |
| Get configuration metadata | `cfg_Configuration_GetByKey.sql` | `cfg.usp_Configuration_GetCatalog` |
| Insert audit event | `aud_AuditEvent_Insert.sql` | `aud.usp_AuditEvent_Insert` |
| Insert security event | `log_SecurityEvent_Insert.sql` | `log.usp_SecurityEvent_Insert` |
| Insert application log | `log_ApplicationLog_Insert.sql` | `log.usp_ApplicationLog_Insert` |

All SQLite values are bound through Dapper parameters. SQL Server procedure
calls are selected in Infrastructure and use `CommandType.StoredProcedure`.
The SQL Server file in `database/sqlserver/stored-procedures/` is a contract
proposal only: it is not executable deployment content and has not been run.
