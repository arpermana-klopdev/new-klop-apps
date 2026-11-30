# KLOP CORE SQLite data dictionary

| SQLite table | SQL Server table | Purpose |
|---|---|---|
| `iam_ServiceAccountTypes` | `iam.ServiceAccountTypes` | Application/admin service account types |
| `iam_ServiceAccounts` | `iam.ServiceAccounts` | Service identities and optimistic version |
| `iam_ApiKeys` | `iam.ApiKeys` | Key identifier, SHA-256 verifier, lifecycle |
| `iam_Roles` | `iam.Roles` | Permission grouping |
| `iam_Permissions` | `iam.Permissions` | Stable authorization policy identifiers |
| `iam_RolePermissions` | `iam.RolePermissions` | Database-backed role grants |
| `iam_ServiceAccountRoles` | `iam.ServiceAccountRoles` | Service account role membership |
| `cfg_ConfigurationCategories` | `cfg.ConfigurationCategories` | Configuration catalog grouping |
| `cfg_ConfigurationValueTypes` | `cfg.ConfigurationValueTypes` | Configuration value type catalog |
| `cfg_SystemConfigurations` | `cfg.SystemConfigurations` | Versioned settings metadata and non-secret values |
| `mst_Environments` | `mst.Environments` | Supported Development/Production environments |
| `mst_Statuses` | `mst.Statuses` | Shared active/inactive status metadata |
| `mst_LogLevels` | `mst.LogLevels` | Severity metadata |
| `mst_EventTypes` | `mst.EventTypes` | Security and audit event catalog |
| `tnt_TenantReferences` | `tnt.TenantReferences` | Future tenant reference key; no seed data |
| `aud_AuditEvents` | `aud.AuditEvents` | Append-only transactional audit events |
| `log_ApplicationLogs` | `log.ApplicationLogs` | Sanitized operational log contract |
| `log_SecurityEvents` | `log.SecurityEvents` | Append-only authentication/authorization events |

UTC timestamps use ISO-8601 text with an explicit UTC offset in SQLite and
`datetimeoffset` in the SQL Server proposal. SQLite uses `RowVersion` integer
increments in application updates; SQL Server should use `rowversion`. SQLite
uses database locking for writes; SQL Server optimistic concurrency must compare
the prior `rowversion` token.

The schema deliberately has no columns or seeded values for user credentials,
documents, jobs, workflows, OCR, AI, or external integrations.
