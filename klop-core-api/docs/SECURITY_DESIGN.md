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
