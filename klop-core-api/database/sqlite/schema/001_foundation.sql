PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS mst_Environments (
    EnvironmentCode TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL UNIQUE,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS mst_Statuses (
    StatusCode TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL UNIQUE,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS mst_LogLevels (
    LogLevelCode TEXT PRIMARY KEY,
    Severity INTEGER NOT NULL UNIQUE CHECK (Severity BETWEEN 0 AND 6),
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS mst_EventTypes (
    EventTypeCode TEXT PRIMARY KEY,
    Category TEXT NOT NULL,
    DisplayName TEXT NOT NULL,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1)),
    UNIQUE (Category, DisplayName)
);

CREATE TABLE IF NOT EXISTS iam_ServiceAccountTypes (
    ServiceAccountTypeCode TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL UNIQUE,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS iam_ServiceAccounts (
    ServiceAccountId TEXT PRIMARY KEY,
    AccountCode TEXT NOT NULL UNIQUE,
    DisplayName TEXT NOT NULL,
    ServiceAccountTypeCode TEXT NOT NULL REFERENCES iam_ServiceAccountTypes(ServiceAccountTypeCode),
    StatusCode TEXT NOT NULL REFERENCES mst_Statuses(StatusCode),
    CreatedAtUtc TEXT NOT NULL,
    CreatedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    UpdatedAtUtc TEXT,
    UpdatedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    RowVersion INTEGER NOT NULL DEFAULT 1 CHECK (RowVersion > 0)
);

CREATE TABLE IF NOT EXISTS iam_ApiKeys (
    ApiKeyId TEXT PRIMARY KEY,
    ServiceAccountId TEXT NOT NULL REFERENCES iam_ServiceAccounts(ServiceAccountId),
    KeyIdentifier TEXT NOT NULL UNIQUE,
    KeyHash BLOB NOT NULL CHECK (length(KeyHash) = 32),
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1)),
    CreatedAtUtc TEXT NOT NULL,
    CreatedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    ExpiresAtUtc TEXT,
    RevokedAtUtc TEXT,
    RevokedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    Description TEXT,
    RowVersion INTEGER NOT NULL DEFAULT 1 CHECK (RowVersion > 0)
);

CREATE INDEX IF NOT EXISTS IX_iam_ApiKeys_ServiceAccountId_Active
    ON iam_ApiKeys(ServiceAccountId, IsActive);

CREATE TABLE IF NOT EXISTS iam_Roles (
    RoleId TEXT PRIMARY KEY,
    RoleCode TEXT NOT NULL UNIQUE,
    DisplayName TEXT NOT NULL,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS iam_Permissions (
    PermissionCode TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL,
    Description TEXT NOT NULL,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS iam_RolePermissions (
    RoleId TEXT NOT NULL REFERENCES iam_Roles(RoleId),
    PermissionCode TEXT NOT NULL REFERENCES iam_Permissions(PermissionCode),
    PRIMARY KEY (RoleId, PermissionCode)
);

CREATE TABLE IF NOT EXISTS iam_ServiceAccountRoles (
    ServiceAccountId TEXT NOT NULL REFERENCES iam_ServiceAccounts(ServiceAccountId),
    RoleId TEXT NOT NULL REFERENCES iam_Roles(RoleId),
    PRIMARY KEY (ServiceAccountId, RoleId)
);

CREATE TABLE IF NOT EXISTS cfg_ConfigurationCategories (
    CategoryCode TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL UNIQUE,
    Description TEXT NOT NULL,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS cfg_ConfigurationValueTypes (
    ValueTypeCode TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL UNIQUE,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1))
);

CREATE TABLE IF NOT EXISTS cfg_SystemConfigurations (
    ConfigurationId TEXT PRIMARY KEY,
    ConfigurationKey TEXT NOT NULL UNIQUE,
    CategoryCode TEXT NOT NULL REFERENCES cfg_ConfigurationCategories(CategoryCode),
    ValueTypeCode TEXT NOT NULL REFERENCES cfg_ConfigurationValueTypes(ValueTypeCode),
    StorageType TEXT NOT NULL CHECK (StorageType IN ('Database', 'SecretReference', 'Environment')),
    ConfigurationValue TEXT,
    SecretReference TEXT,
    DefaultValue TEXT,
    ValidationMetadataJson TEXT,
    IsSensitive INTEGER NOT NULL CHECK (IsSensitive IN (0, 1)),
    IsEditable INTEGER NOT NULL CHECK (IsEditable IN (0, 1)),
    RequiresRestart INTEGER NOT NULL CHECK (RequiresRestart IN (0, 1)),
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1)),
    Version INTEGER NOT NULL DEFAULT 1 CHECK (Version > 0),
    CreatedAtUtc TEXT NOT NULL,
    CreatedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    UpdatedAtUtc TEXT,
    UpdatedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    RowVersion INTEGER NOT NULL DEFAULT 1 CHECK (RowVersion > 0),
    CHECK (IsSensitive = 0 OR ConfigurationValue IS NULL)
);

CREATE TABLE IF NOT EXISTS tnt_TenantReferences (
    TenantReference TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL,
    StatusCode TEXT NOT NULL REFERENCES mst_Statuses(StatusCode),
    CreatedAtUtc TEXT NOT NULL,
    CreatedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    UpdatedAtUtc TEXT,
    UpdatedByServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    RowVersion INTEGER NOT NULL DEFAULT 1 CHECK (RowVersion > 0)
);

CREATE TABLE IF NOT EXISTS aud_AuditEvents (
    AuditEventId TEXT PRIMARY KEY,
    OccurredAtUtc TEXT NOT NULL,
    ActorServiceAccountId TEXT NOT NULL REFERENCES iam_ServiceAccounts(ServiceAccountId),
    PlatformUserReference TEXT,
    TenantReference TEXT REFERENCES tnt_TenantReferences(TenantReference),
    ActionCode TEXT NOT NULL,
    EntityType TEXT NOT NULL,
    EntityIdentifier TEXT,
    MetadataJson TEXT,
    CorrelationId TEXT,
    Outcome TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_aud_AuditEvents_OccurredAtUtc
    ON aud_AuditEvents(OccurredAtUtc DESC);
CREATE INDEX IF NOT EXISTS IX_aud_AuditEvents_Entity
    ON aud_AuditEvents(EntityType, EntityIdentifier);

CREATE TABLE IF NOT EXISTS log_ApplicationLogs (
    LogId TEXT PRIMARY KEY,
    OccurredAtUtc TEXT NOT NULL,
    LogLevelCode TEXT NOT NULL REFERENCES mst_LogLevels(LogLevelCode),
    ApplicationName TEXT NOT NULL,
    EnvironmentCode TEXT NOT NULL REFERENCES mst_Environments(EnvironmentCode),
    SourceContext TEXT,
    EventCode TEXT,
    MessageTemplate TEXT NOT NULL,
    SanitizedPropertiesJson TEXT,
    CorrelationId TEXT,
    TraceId TEXT,
    RequestId TEXT,
    ServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    TenantReference TEXT REFERENCES tnt_TenantReferences(TenantReference),
    HttpMethod TEXT,
    RouteTemplate TEXT,
    HttpStatusCode INTEGER,
    DurationMilliseconds REAL,
    SanitizedException TEXT
);

CREATE INDEX IF NOT EXISTS IX_log_ApplicationLogs_OccurredAtUtc
    ON log_ApplicationLogs(OccurredAtUtc DESC);
CREATE INDEX IF NOT EXISTS IX_log_ApplicationLogs_CorrelationId
    ON log_ApplicationLogs(CorrelationId);

CREATE TABLE IF NOT EXISTS log_SecurityEvents (
    SecurityEventId TEXT PRIMARY KEY,
    OccurredAtUtc TEXT NOT NULL,
    EventCode TEXT NOT NULL,
    Outcome TEXT NOT NULL,
    ServiceAccountId TEXT REFERENCES iam_ServiceAccounts(ServiceAccountId),
    KeyIdentifier TEXT,
    CorrelationId TEXT,
    RequestId TEXT
);

CREATE INDEX IF NOT EXISTS IX_log_SecurityEvents_OccurredAtUtc
    ON log_SecurityEvents(OccurredAtUtc DESC);

CREATE TRIGGER IF NOT EXISTS TR_aud_AuditEvents_NoUpdate
BEFORE UPDATE ON aud_AuditEvents
BEGIN
    SELECT RAISE(ABORT, 'Audit events are append-only');
END;

CREATE TRIGGER IF NOT EXISTS TR_aud_AuditEvents_NoDelete
BEFORE DELETE ON aud_AuditEvents
BEGIN
    SELECT RAISE(ABORT, 'Audit events are append-only');
END;

CREATE TRIGGER IF NOT EXISTS TR_log_SecurityEvents_NoUpdate
BEFORE UPDATE ON log_SecurityEvents
BEGIN
    SELECT RAISE(ABORT, 'Security events are append-only');
END;

CREATE TRIGGER IF NOT EXISTS TR_log_SecurityEvents_NoDelete
BEFORE DELETE ON log_SecurityEvents
BEGIN
    SELECT RAISE(ABORT, 'Security events are append-only');
END;

PRAGMA user_version = 1;
