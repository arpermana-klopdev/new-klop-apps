# KLOP CORE API

**KLOP CORE FOUNDATION v1.0 — DRAFT / REVIEW REQUIRED**

An independent .NET 10 Controller-based service foundation for KLOP CORE. The
solution is contained in this `klop-core-api` folder; its HTTP service assembly
is `KLOP.Core.Api`. It does not reference or modify the existing KLOP NEXT
Platform API.

## Status

Implemented: Clean Architecture project boundaries, controller routing, static
service API-key authentication, database-backed permission checks, Development
SQLite initialization, parameterized named queries, SQL Server Stored Procedure
call contracts, basic configuration metadata, ProblemDetails, correlation IDs,
safe Serilog console request events, bounded Development SQLite operational
logs, append-only audit/security records, tests, and an offline SQLite design
snapshot.

Proposed/HOLD: Production SQL Server connectivity and deployment, production
credentials, SQL Server schema/procedure execution, administrative APIs, log
retention, migrations, OTLP export, and all business processing components.
This is not Production Ready and is not FROZEN.

The invoice document-job API and SQLite v2 data model are design proposals
only; no document-job routes, worker, OCR/AI processing, storage adapters, or
output generation are implemented. See
[the CORE-01 audit and contract](docs/CORE_01_AUDIT_AND_JOB_CONTRACT.md),
[the OpenAPI proposal](docs/openapi/document-jobs-v1.yaml), and
[the SQLite v2 proposal](docs/SQLITE_V2_INVOICE_PROPOSAL.md).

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
`database/studio/KlopCoreDB.db` design snapshot. Start the API once, stop it,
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

All routes require service authentication. Sensitive configuration values,
credential hashes, and operational database details are not returned. Swagger
UI and its OpenAPI document are enabled only in Development and require a valid
service API key.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/SECURITY_DESIGN.md](docs/SECURITY_DESIGN.md),
and [docs/DEVELOPMENT_ROADMAP.md](docs/DEVELOPMENT_ROADMAP.md) for boundaries,
security prerequisites, and remaining work.
