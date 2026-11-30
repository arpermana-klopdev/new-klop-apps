# Validation report

Status: **DRAFT / REVIEW REQUIRED**. Validation claims apply only to the
Development SQLite foundation. They do not prove SQL Server compatibility or
Production readiness.

Run from the `klop-core` directory:

```powershell
dotnet restore .\KLOP.Core.sln
dotnet build .\KLOP.Core.sln --configuration Release
dotnet test .\KLOP.Core.sln --configuration Release
pwsh -NoLogo -NoProfile -File .\scripts\validate-architecture.ps1
pwsh -NoLogo -NoProfile -File .\scripts\build-database.ps1
pwsh -NoLogo -NoProfile -File .\scripts\validate-database.ps1
```

## Verified locally

- `dotnet build .\klop-core\KLOP.Core.sln --configuration Release` — passed,
  0 warnings and 0 errors across all 9 solution projects.
- `dotnet test .\klop-core\KLOP.Core.sln --configuration Release` — passed:
  13 unit tests and 15 integration tests; 28 total, 0 failed.
- `pwsh -NoLogo -NoProfile -File .\klop-core\scripts\validate-architecture.ps1`
  — passed dependency-direction and controller-only route checks.
- Database Studio build was run twice — the deterministic snapshot SHA-256
  matched both runs: `e5c494f90d02e284ea85419a9322fab214d48db386bfbbc6919c20e49d35b96f`.
- Database validation — passed: SQLite `integrity_check=ok`, zero FK
  violations, schema version 1, 18 tables, 2 synthetic service accounts, 0 API
  keys, Development/Production environments only.

The test host verified 401 for missing/invalid keys, 403 for denied permission,
503 on credential-store failure, valid synthetic APPLICATION/ADMIN identity,
health/readiness/version/configuration routes, Development OpenAPI key
protection, database-backed permissions, audit transaction rollback/commit,
SQLite query parameterization, and append-only security/audit behavior.

Not verified: Gitleaks CI execution, SQL Server runtime or procedure execution,
Production environment behavior beyond HOLD configuration validation, external
deployment/network controls, and database-backed application-log ingestion.
No live SQL Server was used. The current commit SHA is reported with the draft
Pull Request; it cannot be embedded in this self-versioned manifest.
