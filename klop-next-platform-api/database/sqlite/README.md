# Development SQLite runtime

This is an explicitly selected, Development-only provider. Its normal API connections remain SQLite read-only for bootstrap, master data, and public Terms reads. A separate capability opens only the dedicated provisioned runtime file for the single atomic PERSONAL registration operation after the explicit v1.3 local setup has been applied. It does not replace the default SQL Server provider or enable login, verification, resend, sessions, onboarding, tenant/RBAC, administrative legal workflows, configuration management, notifications, or SMTP. Unsupported operations retain their fail-closed behavior and protected routes retain their existing authentication and authorization requirements.

The source is the offline, sanitized `database/studio/v1.2/KlopPlatform.db` projection. The provisioner verifies its pinned SHA-256, copies it to `database/runtime/KlopPlatform.db`, activates and seeds only the existing runtime-setting rows, and sets SQLite `user_version` to `120` (runtime recipe v1.2). Default provisioning remains disabled for both registration types and creates no users, tenants, role assignments, or grants. It refuses to overwrite an existing destination and verifies schema, foreign keys, integrity, and emptiness. The v1.3 opt-in setup upgrades only this existing runtime copy to `user_version=121`, adds runtime provenance metadata and the `legal.maximum_upload_bytes` setting, installs a synthetic PDF marked as non-production, publishes it only for the active PERSONAL master, then enables PERSONAL registration. ORGANIZATION remains disabled. It never writes to the 29 historical Studio v1.2 files or silently creates/recreates a runtime database.

SQLite stores UTC timestamps as the existing ISO-8601 text representation and row versions as 8-byte blobs. The runtime adapter uses the existing `ValueType`/`StorageType` columns and active configuration rows; it does not translate or weaken settings validation. Runtime configuration is authoritative in `cfg__SystemConfigurations`. Legal-consent enforcement remains enabled; registration and outbound notification settings remain disabled until the explicit setup command runs. The existing Development terms-bypass launch setting is ignored in SQLite mode. No SMTP transport or Key Vault call is made in SQLite mode. A successful registration returns the existing generic 202 envelope and explicitly states that no verification email is delivered in this Development SQLite environment. The challenge stores only the SHA-256 token hash; the raw token is not returned, logged, or retrievable. Signing uses the existing ephemeral Development key when Key Vault is not configured.

The writable SQLite registration connection uses native file-identity APIs and is supported on Windows and Linux only. macOS is not supported for the writable registration runtime; do not infer support from the shared provisioning or read-only SQLite tooling.

## Linux

From the repository root:

```sh
python3 -B klop-next-platform-api/database/sqlite/provision.py
cd klop-next-platform-api
python3 -B database/sqlite/setup_personal_registration.py
export LegalDocuments__StorageRoot="$(pwd)/database/runtime/legal-documents"
Database__Provider=SQLite dotnet run --project src/KLOP.Platform.Api/KLOP.Platform.Api.csproj
```

## Windows PowerShell

From the repository root:

```powershell
py -3 klop-next-platform-api/database/sqlite/provision.py
Set-Location klop-next-platform-api
py -3 database/sqlite/setup_personal_registration.py
$env:LegalDocuments__StorageRoot = (Join-Path (Get-Location) "database/runtime/legal-documents")
$env:Database__Provider = "SQLite"
dotnet run --project src/KLOP.Platform.Api/KLOP.Platform.Api.csproj
```

`Database:SQLite:Path` (environment variable `Database__SQLite__Path`) optionally overrides the runtime path. Relative overrides resolve from the Platform repository root, not the current working directory. Startup never creates, seeds, or recreates a database; a missing file, unsupported `user_version`, invalid source checksum, missing required setting, or invalid setting prevents startup. Do not copy the Studio file directly as a runtime database.

The default v1.2 runtime supports readiness/liveness, master-data reads, and startup/readiness configuration lookup; registration is disabled. After the explicit setup, anonymous public Terms metadata/PDF retrieval and PERSONAL registration are enabled. Registration is atomic across user, credential, email challenge, draft application/history, exact Terms consent, and allowlisted audit rows. Duplicate normalized email remains a generic 202 response and creates no extra records. The SQLite runtime still does not deliver email, verify accounts, support resend/login/session, onboarding, tenant creation/membership/RBAC, or administrative legal/configuration/notification workflows. SQLite remains a local test capability, not production deployment. No real legal documents, users, grants, credentials, or persistent test database are seeded.

The writable connection is isolated to the file named `KlopPlatform.db` in a `runtime` directory, checks non-link filesystem identity, hard-link count, reparse/symlink path components, source identity, provenance marker, schema version, and sidecars before use, and enables foreign keys with a five-second timeout. Each registration uses a serialized immediate transaction and named parameters; validation/master/configuration/audit failures roll back all records. Do not copy, rename, alias, or reuse a Studio database as a runtime database. The setup command is safe to repeat after success; it refuses unknown versions or partial/unprovisioned files.

To reset only a disposable local runtime, stop the API and delete `database/runtime/KlopPlatform.db`, its `-wal`, `-shm`, and `-journal` companions, and the private `database/runtime/legal-documents/` directory. Run the normal provision command and opt-in setup again. Never remove or rebuild files under `database/studio/`.

To roll back locally, unset `Database__Provider` (or set it to `SqlServer`) and configure SQL Server as before; no SQL Server contract or default was changed. To discard a disposable local runtime, stop the API and delete `database/runtime/KlopPlatform.db` and its `-wal`, `-shm`, and `-journal` companions.

Platform CI also runs `python3 -B database/sqlite/api_smoke_test.py` after building the API. It provisions an isolated temporary database, starts the actual Development API host, exercises health and catalog HTTP contracts plus protected/unavailable routes, and verifies that startup failures, provisioning refusals, and API reads do not alter the runtime or Studio source. Local SQL Server and SMTP loopback sentinels verify that SQLite mode does not connect to either dependency; the Development host uses the existing ephemeral signing key and no Key Vault URI.
