/*
HOLD / PROPOSAL ONLY.
Do not execute. SQL Server schema, database, credentials, or procedures are
not provisioned by this project. Dapper call contracts are listed in
docs/STORED_PROCEDURE_MAPPING.md.

Required procedure contracts:
  iam.usp_ApiKey_GetByIdentifier
    @KeyIdentifier nvarchar(32)
    returns key hash (varbinary(32)), lifecycle metadata, and service identity
  iam.usp_ApiKey_Provision
    @ApiKeyId uniqueidentifier, @ServiceAccountId uniqueidentifier,
    @KeyIdentifier nvarchar(32), @KeyHash varbinary(32), lifecycle metadata
  iam.usp_Permission_GetEffective
    @ServiceAccountId uniqueidentifier
    returns zero or more stable PermissionCode values; zero rows means deny
  cfg.usp_Configuration_GetCatalog
    returns metadata only; never returns sensitive ConfigurationValue
  aud.usp_AuditEvent_Insert
    inserts within the caller's transaction; append-only
  log.usp_SecurityEvent_Insert
    inserts sanitized security metadata; never receives a secret or raw API key
  log.usp_ApplicationLog_Insert
    inserts already-sanitized structured log data
*/
