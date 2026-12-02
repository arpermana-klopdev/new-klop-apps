# KLOP CORE API

**KLOP CORE IMPLEMENTATION v1.1 — DRAFT / OWNER REVIEW REQUIRED**

An independent .NET 10 Controller-based service foundation for KLOP CORE. The
solution is contained in this `klop-core-api` folder; its HTTP service assembly
is `KLOP.Core.Api`. It does not reference or modify the existing KLOP NEXT
Platform API.

## Status

Implemented: Clean Architecture project boundaries, controller routing, static
service API-key authentication, database-backed permission checks, additive
SQLite v2 migration, verified Platform identity assertions, tenant-scoped
document groups, private multiple-PDF uploads, immutable versions, per-version
review, scoped configuration, private local storage, and an S3 adapter. Upload,
version, and review operations do not create processing jobs.

Future/HOLD: Manual Run/job APIs and worker, OCR/AI, canonical invoice
validation, Excel output, Azure integrations, Production SQL Server
connectivity/deployment, log retention, and OTLP export. SQL Server remains
HOLD; no live cloud call or credential is used. This is not Production Ready
and is not FROZEN.

The revised scope is documented in the
[implementation audit](docs/CORE_01_AUDIT_AND_JOB_CONTRACT.md), the
[implemented document-management OpenAPI](docs/openapi/document-management-v1.yaml),
the [future manual Run contract](docs/openapi/document-jobs-v1.yaml), and the
[migration, ERD, dictionary and UAT guide](docs/DOCUMENT_MANAGEMENT_V1_1.md).

## Prerequisites

- .NET 10 SDK/runtime
- PowerShell 7 (for the included validation wrappers)
- Git; Go is needed only by the optional GitHub Actions secret-scan job

## Development

From the repository root in PowerShell:

```powershell
Set-Location .\klop-core-api
dotnet restore .\KLOP.Core.sln
dotnet build .\KLOP.Core.sln --configuration Release
dotnet test .\KLOP.Core.sln --configuration Release
pwsh -NoLogo -NoProfile -File .\scripts\validate-architecture.ps1
pwsh -NoLogo -NoProfile -File .\scripts\build-database.ps1
pwsh -NoLogo -NoProfile -File .\scripts\validate-database.ps1
```

The Development API initializes `src/KLOP.Core.Api/App_Data/KlopCoreDB.db`;
the ignored runtime database is separate from the committed
`database/studio/KlopCoreDB.db` design snapshot. The Studio builder rebuilds
the historical v1 snapshot from the `001_foundation.sql` schema and seeds;
the runtime initializer also applies later migrations. Start the API once, stop it,
then provision a synthetic local credential. Development operational request
logs are enabled by `KlopCore:Logging:DatabaseEnabled` in
`appsettings.Development.json`; the shared default is disabled and Production
does not register the SQLite logging buffer. The queue is bounded to 512
records, drops new records when full, and keeps safe console output as fallback.
No retention job or OTLP exporter is active. Provisioning prints the raw key
once; save it securely and never paste it into source control, logs, or issue
comments.

```powershell
Set-Location .\src\KLOP.Core.Api
dotnet run
# Stop the API, then return to the klop-core-api directory.
Set-Location ..\..
.\scripts\provision-local-api-key.ps1 -AccountCode KLOP_PLATFORM_APP
Set-Location .\src\KLOP.Core.Api
dotnet run
```

Send the resulting value in `X-API-Key`. `KLOP_CORE_ADMIN` is for controlled
local administration only; administrative credential-management endpoints are
not exposed. Production service credentials must be provisioned independently.

## API foundation

- `GET /api/v1/system/health`
- `GET /api/v1/system/readiness`
- `GET /api/v1/system/version`
- `GET /api/v1/service-accounts/me`
- `GET /api/v1/configurations?page=1&pageSize=50`

## Document-management APIs

The MVC APIs under `/api/v1/document-types`, `/api/v1/document-groups`,
`/api/v1/documents`, and `/api/v1/document-configurations` require both a
service API key with the exact database-backed permission and a verified
Platform identity assertion. The Platform remains the only browser-facing
gateway. See the OpenAPI contract and UAT guide for upload limits, version
review, configuration versioning, and setup.

There is deliberately no Run/job endpoint, worker dispatch, OCR, or AI. A
future manual Run must select an exact approved document version, authorize the
actor, pin applicable configuration and idempotency, and commit its job and
outbox before returning 202. The separate job OpenAPI is design-only.

All routes require service authentication. Sensitive configuration values,
credential hashes, and operational database details are not returned. Swagger
UI and its OpenAPI document are enabled only in Development and require a valid
service API key.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/SECURITY_DESIGN.md](docs/SECURITY_DESIGN.md),
and [docs/DEVELOPMENT_ROADMAP.md](docs/DEVELOPMENT_ROADMAP.md) for boundaries,
security prerequisites, and remaining work.
