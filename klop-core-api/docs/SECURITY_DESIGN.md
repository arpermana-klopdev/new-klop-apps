# Security design

Authentication is service-to-service only. There is no user registration,
password login, JWT issuance, interactive admin, or email flow. API secrets are
256-bit random values; the database stores a 32-byte SHA-256 verifier and
identifier, and comparisons are constant-time. Authentication fails closed on
credential-store errors. Authorization is database-backed and deny-by-default.

Never commit operational keys. The local provisioning tool writes only to the
Development runtime SQLite database, never to the design snapshot. Secret
rotation/revocation metadata is supported; operational key-management API
contracts remain disabled.

Deployment must provide private network restrictions and HTTPS. A key alone is
not network identity. Production SQL Server credentials, migrations,
deployment, external integrations, and security review are HOLD items. API
errors do not include stack traces or connection details. No permissive CORS is
configured.

Swagger and OpenAPI are Development-only and require the same valid service
key as API routes. Authorization remains database-backed and deny-by-default;
unknown permission requirements do not grant access. Credential-store
availability failures fail closed and return 503, missing or invalid keys
return 401, and authenticated permission denials return 403.

Future Platform integration is not implemented. Its contract must derive actor
and tenant context from a trusted Platform session, use separate APPLICATION
and ADMIN keys, store secrets outside source control, and enforce HTTPS and a
private network. Client-supplied tenant identifiers or an API key alone are not
trusted caller identity.
