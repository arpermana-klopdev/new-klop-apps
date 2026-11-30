# Authorization matrix

Permission identifiers are stable policy names. Effective permissions are
queried from `iam_RolePermissions`, `iam_ServiceAccountRoles`, and
`iam_Permissions` for each authentication. Missing or inactive permission
mapping means denial. Controllers do not contain role-to-permission grants.

| Permission | APPLICATION | ADMIN | Exposed endpoint |
|---|---:|---:|---|
| `system.info.read` | Yes | Yes | Health, readiness, version |
| `configuration.read` | Yes | Yes | Configuration metadata |
| `configuration.manage` | No | Yes | None; not enabled |
| `master-data.read` | Yes | Yes | None yet |
| `master-data.manage` | No | Yes | None; not enabled |
| `service-account.read` | No | Yes | Safe `/me` metadata uses authentication |
| `api-key.manage` | No | Yes | None; no lifecycle endpoint |
| `tenant-reference.read` | Yes | Yes | None yet |
| `tenant-reference.manage` | No | Yes | None; not enabled |
| `monitoring.read` | Yes | Yes | None yet |
| `application-log.read` | Yes | Yes | None yet |
| `security-event.read` | Yes | Yes | None yet |
| `audit-history.read` | Yes | Yes | None yet |

This is the initial proposed matrix, stored in the database design seed. Review
and owner approval are required before enabling administrative operations.
