# Configuration catalog

`cfg_SystemConfigurations` stores key, category, value type, storage type,
default, validation metadata, sensitivity/editability/restart flags, status,
version, timestamps, actor, and concurrency metadata. Seeded values are
synthetic operational defaults only. Sensitive entries must keep
`ConfigurationValue` null and use a secret reference or bootstrap environment
setting; no actual secret values are seeded.

The read-only `GET /api/v1/configurations` returns metadata only, omits values,
and is permission protected and paginated. Configuration mutation and
database-driven runtime overrides are not enabled. Supported environments are
Development and Production. Development defaults to SQLite; Production SQL
Server remains HOLD and is not auto-provisioned or migrated.
