# Development SQLite runtime

This is an explicitly selected, Development-only provider for bootstrap and read-only master-data validation. API connections open the provisioned copy in SQLite read-only mode; the separate provisioner is the only supported writer in this foundation step. It does not replace the default SQL Server provider and does not implement registration, authentication sessions, tenant/RBAC workflows, legal-document workflows, configuration management, or notification management. Those operations return the normal safe `503 FEATURE_UNAVAILABLE` envelope. Protected routes retain their existing authentication and authorization requirements.

The source is the offline, sanitized `database/studio/v1.2/KlopPlatform.db` projection. The provisioner verifies its pinned SHA-256, copies it to `database/runtime/KlopPlatform.db`, activates and seeds only the existing runtime-setting rows, and sets SQLite `user_version` to `120` (runtime recipe v1.2). It refuses to overwrite an existing destination, rejects destinations inside the Studio tree, verifies the copied schema/foreign keys/integrity and confirms there are no users, tenants, role assignments, or grants. No runtime database or journal files are committed. The source Studio binaries and historical assets are never opened for writing.

SQLite stores UTC timestamps as the existing ISO-8601 text representation and row versions as 8-byte blobs. The runtime adapter uses the existing `ValueType`/`StorageType` columns and active configuration rows; it does not translate or weaken settings validation. Runtime configuration is authoritative in `cfg__SystemConfigurations`. Legal-consent enforcement remains enabled; self-registration and outbound notification settings remain disabled, and the notification SMTP address is under the reserved `.invalid` domain. The existing Development terms-bypass launch setting is ignored in SQLite mode so it cannot conflict with or disable the database legal-consent policy. No SMTP transport or Key Vault call is made in SQLite mode. Signing uses the existing ephemeral Development key when Key Vault is not configured.

## Linux/macOS

From the repository root:

```sh
python3 -B klop-next-platform-api/database/sqlite/provision.py
cd klop-next-platform-api
Database__Provider=SQLite dotnet run --project src/KLOP.Platform.Api/KLOP.Platform.Api.csproj
```

## Windows PowerShell

From the repository root:

```powershell
py -3 klop-next-platform-api/database/sqlite/provision.py
Set-Location klop-next-platform-api
$env:Database__Provider = "SQLite"
dotnet run --project src/KLOP.Platform.Api/KLOP.Platform.Api.csproj
```

`Database:SQLite:Path` (environment variable `Database__SQLite__Path`) optionally overrides the runtime path. Relative overrides resolve from the Platform repository root, not the current working directory. Startup never creates, seeds, or recreates a database; a missing file, unsupported `user_version`, invalid source checksum, missing required setting, or invalid setting prevents startup. Do not copy the Studio file directly as a runtime database.

The SQLite mode supports readiness/liveness, `GET /api/v1/master/organization-types`, `GET /api/v1/master/tenant-types`, and the startup/readiness configuration lookup. Other persistence operations, including registration, verification/login/session, onboarding, tenant management, permission discovery, legal-document administration, notification management, role-permission management, and system-configuration management, are intentionally unavailable and fail closed with 503 when they reach persistence. Existing policy-disabled operations may be rejected earlier by their normal validation/policy response. Existing protected routes still require valid authentication; unsupported permission checks never grant access. The API reports partial feature readiness only. It is not production-ready or full application E2E-ready. SQL Server/live deployment, SMTP delivery, registration, login/session flows, tenant/RBAC, and management remain on HOLD.

To roll back locally, unset `Database__Provider` (or set it to `SqlServer`) and configure SQL Server as before; no SQL Server contract or default was changed. To discard a disposable local runtime, stop the API and delete `database/runtime/KlopPlatform.db` and its `-wal`, `-shm`, and `-journal` companions.

Platform CI also runs `python3 -B database/sqlite/api_smoke_test.py` after building the API. It provisions an isolated temporary database, starts the actual Development API host, exercises health and catalog HTTP contracts plus protected/unavailable routes, and verifies that startup failures, provisioning refusals, and API reads do not alter the runtime or Studio source. Local SQL Server and SMTP loopback sentinels verify that SQLite mode does not connect to either dependency; the Development host uses the existing ephemeral signing key and no Key Vault URI.
