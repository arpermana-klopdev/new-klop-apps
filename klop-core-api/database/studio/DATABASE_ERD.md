# KLOP CORE database ERD

```mermaid
erDiagram
  iam_ServiceAccountTypes ||--o{ iam_ServiceAccounts : classifies
  mst_Statuses ||--o{ iam_ServiceAccounts : status
  iam_ServiceAccounts ||--o{ iam_ApiKeys : owns
  iam_ServiceAccounts ||--o{ iam_ServiceAccountRoles : assigned
  iam_Roles ||--o{ iam_ServiceAccountRoles : grants
  iam_Roles ||--o{ iam_RolePermissions : contains
  iam_Permissions ||--o{ iam_RolePermissions : assigned
  cfg_ConfigurationCategories ||--o{ cfg_SystemConfigurations : groups
  cfg_ConfigurationValueTypes ||--o{ cfg_SystemConfigurations : types
  iam_ServiceAccounts ||--o{ aud_AuditEvents : actor
  tnt_TenantReferences ||--o{ aud_AuditEvents : scope
  iam_ServiceAccounts ||--o{ log_ApplicationLogs : associated
  iam_ServiceAccounts ||--o{ log_SecurityEvents : associated
```

SQLite uses `schema_prefix_TableName`; the SQL Server target uses `schema.TableName`.
Audit and security-event records are append-only. No operational API-key rows or
business/tenant records are present in the committed design snapshot.
