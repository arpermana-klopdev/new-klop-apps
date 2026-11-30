INSERT OR IGNORE INTO mst_Environments (EnvironmentCode, DisplayName, IsActive) VALUES
    ('Development', 'Development', 1),
    ('Production', 'Production', 1);

INSERT OR IGNORE INTO mst_Statuses (StatusCode, DisplayName, IsActive) VALUES
    ('Active', 'Active', 1),
    ('Inactive', 'Inactive', 1),
    ('Revoked', 'Revoked', 1);

INSERT OR IGNORE INTO mst_LogLevels (LogLevelCode, Severity, IsActive) VALUES
    ('Verbose', 0, 1),
    ('Debug', 1, 1),
    ('Information', 2, 1),
    ('Warning', 3, 1),
    ('Error', 4, 1),
    ('Fatal', 5, 1);

INSERT OR IGNORE INTO mst_EventTypes (EventTypeCode, Category, DisplayName, IsActive) VALUES
    ('authentication.succeeded', 'Security', 'Authentication succeeded', 1),
    ('authentication.failed', 'Security', 'Authentication failed', 1),
    ('authorization.denied', 'Security', 'Authorization denied', 1),
    ('api-key.lifecycle', 'Security', 'API key lifecycle change', 1);

INSERT OR IGNORE INTO iam_ServiceAccountTypes (ServiceAccountTypeCode, DisplayName, IsActive) VALUES
    ('APPLICATION', 'Application service account', 1),
    ('ADMIN', 'Administrative service account', 1);

INSERT OR IGNORE INTO iam_ServiceAccounts
    (ServiceAccountId, AccountCode, DisplayName, ServiceAccountTypeCode, StatusCode, CreatedAtUtc)
VALUES
    ('68c4fe11-49aa-4ba2-9000-000000000001', 'KLOP_PLATFORM_APP',
     'KLOP NEXT Platform API', 'APPLICATION', 'Active', '2026-01-01T00:00:00.0000000+00:00'),
    ('68c4fe11-49aa-4ba2-9000-000000000002', 'KLOP_CORE_ADMIN',
     'KLOP CORE Administrative Service', 'ADMIN', 'Active', '2026-01-01T00:00:00.0000000+00:00');

INSERT OR IGNORE INTO iam_Roles (RoleId, RoleCode, DisplayName, IsActive) VALUES
    ('68c4fe11-49aa-4ba2-9000-000000000101', 'APPLICATION', 'Application operational access', 1),
    ('68c4fe11-49aa-4ba2-9000-000000000102', 'ADMIN', 'Administrative access', 1);

INSERT OR IGNORE INTO iam_Permissions (PermissionCode, DisplayName, Description, IsActive) VALUES
    ('system.info.read', 'Read system information', 'Read health, readiness, and version.', 1),
    ('configuration.read', 'Read configuration metadata', 'Read non-sensitive configuration metadata.', 1),
    ('configuration.manage', 'Manage configuration', 'Proposed administrative configuration permission.', 1),
    ('master-data.read', 'Read master data', 'Read approved master data.', 1),
    ('master-data.manage', 'Manage master data', 'Proposed administrative master-data permission.', 1),
    ('service-account.read', 'Read service accounts', 'Read safe service-account metadata.', 1),
    ('api-key.manage', 'Manage API keys', 'Proposed API-key lifecycle permission.', 1),
    ('tenant-reference.read', 'Read tenant references', 'Read approved tenant references.', 1),
    ('tenant-reference.manage', 'Manage tenant references', 'Proposed administrative tenant permission.', 1),
    ('monitoring.read', 'Read monitoring', 'Read operational monitoring metadata.', 1),
    ('application-log.read', 'Read application logs', 'Read sanitized application logs.', 1),
    ('security-event.read', 'Read security events', 'Read security event metadata.', 1),
    ('audit-history.read', 'Read audit history', 'Read append-only audit events.', 1);

INSERT OR IGNORE INTO iam_RolePermissions (RoleId, PermissionCode)
SELECT '68c4fe11-49aa-4ba2-9000-000000000101', PermissionCode
FROM iam_Permissions
WHERE PermissionCode IN (
    'system.info.read',
    'configuration.read',
    'master-data.read',
    'tenant-reference.read',
    'monitoring.read',
    'application-log.read',
    'security-event.read',
    'audit-history.read'
);

INSERT OR IGNORE INTO iam_RolePermissions (RoleId, PermissionCode)
SELECT '68c4fe11-49aa-4ba2-9000-000000000102', PermissionCode
FROM iam_Permissions;

INSERT OR IGNORE INTO iam_ServiceAccountRoles (ServiceAccountId, RoleId) VALUES
    ('68c4fe11-49aa-4ba2-9000-000000000001', '68c4fe11-49aa-4ba2-9000-000000000101'),
    ('68c4fe11-49aa-4ba2-9000-000000000002', '68c4fe11-49aa-4ba2-9000-000000000102');

INSERT OR IGNORE INTO cfg_ConfigurationCategories (CategoryCode, DisplayName, Description, IsActive) VALUES
    ('logging', 'Logging', 'Operational logging settings and metadata.', 1),
    ('security', 'Security', 'Security policy metadata; no credentials.', 1),
    ('database', 'Database', 'Database provider and operational metadata.', 1);

INSERT OR IGNORE INTO cfg_ConfigurationValueTypes (ValueTypeCode, DisplayName, IsActive) VALUES
    ('string', 'String', 1),
    ('integer', 'Integer', 1),
    ('boolean', 'Boolean', 1),
    ('json', 'JSON', 1);

INSERT OR IGNORE INTO cfg_SystemConfigurations
    (ConfigurationId, ConfigurationKey, CategoryCode, ValueTypeCode, StorageType,
     ConfigurationValue, DefaultValue, ValidationMetadataJson, IsSensitive,
     IsEditable, RequiresRestart, IsActive, Version, CreatedAtUtc)
VALUES
    ('68c4fe11-49aa-4ba2-9000-000000000201', 'logging.minimum-level',
     'logging', 'string', 'Database', 'Information', 'Information',
     '{"allowed":["Verbose","Debug","Information","Warning","Error","Fatal"]}',
     0, 1, 0, 1, 1, '2026-01-01T00:00:00.0000000+00:00'),
    ('68c4fe11-49aa-4ba2-9000-000000000202', 'logging.retention-days',
     'logging', 'integer', 'Database', '90', '90',
     '{"minimum":1,"maximum":3650}',
     0, 1, 0, 1, 1, '2026-01-01T00:00:00.0000000+00:00'),
    ('68c4fe11-49aa-4ba2-9000-000000000203', 'logging.enabled',
     'logging', 'boolean', 'Database', 'true', 'true', NULL,
     0, 1, 0, 1, 1, '2026-01-01T00:00:00.0000000+00:00'),
    ('68c4fe11-49aa-4ba2-9000-000000000204', 'security.api-key-rotation-days',
     'security', 'integer', 'Database', NULL, '90',
     '{"minimum":1,"maximum":365}',
     0, 0, 0, 1, 1, '2026-01-01T00:00:00.0000000+00:00');

