# Validation report

**KLOP CORE FOUNDATION v1.0 — DRAFT / REVIEW REQUIRED**

Local validation ran on Linux. The .NET commands were run from a temporary
directory containing a temporary `global.json` with SDK `10.0.404` pinned;
`$repo` was `/home/runner/work/new-klop-apps/new-klop-apps` and `$tmp` was
created with `mktemp -d`. The directory was entered before invoking `dotnet`,
so it selected the temporary SDK pin. For the SQLite commands, `$tmp/database`
was populated with `$repo/klop-core-api/database/sqlite`. Other paths below
are relative to that repository root. No live SQL Server, external service,
SMTP, production credential, deployment, or real tenant data was used.

## Local commands and results

| Command | Result |
|---|---|
| `dotnet restore "$repo/klop-core-api/KLOP.Core.sln"` | Passed; dependencies restored with .NET SDK 10.0.404. |
| `dotnet build "$repo/klop-core-api/KLOP.Core.sln" --configuration Release --no-restore` | Passed; 0 warnings, 0 errors. |
| `dotnet test "$repo/klop-core-api/KLOP.Core.sln" --configuration Release --no-build` | Passed; 16 unit tests and 18 integration tests, 34 total, 0 failed. |
| `pwsh -NoLogo -NoProfile -File klop-core-api/scripts/validate-architecture.ps1` | Passed dependency direction, controller registration, attribute routing, forbidden route methods, and `MapPath` checks. |
| `dotnet run --project "$repo/klop-core-api/scripts/KLOP.Core.DatabaseStudio/KLOP.Core.DatabaseStudio.csproj" --configuration Release --no-build -- build "$tmp"` and the same command with `validate "$tmp"` | Passed against a temporary project root containing `database/sqlite`; `integrity=ok`, 0 foreign-key violations, schema version 1, 18 tables, 2 synthetic service accounts, 0 API keys. |
| PyYAML `BaseLoader` parse of `.github/workflows/klop-core-ci.yml` | Passed; expected triggers/jobs/permissions parsed, no deployment step. `actionlint` is not installed. |
| Runtime secret scan of changed/created files | Passed; no secrets detected. Gitleaks workflow installation/execution was not run locally. |

CI selects the supported .NET 10 line and Go `1.26.x`; Gitleaks is pinned to
`v8.30.1` (the dependency advisory check reported no known vulnerabilities).

The test host emits a non-failing warning that it cannot determine an HTTPS port
for redirection under `TestServer`. HTTPS termination and private-network
controls remain deployment prerequisites, not locally verified controls.

## SQLite artifact reconciliation

The checked-in historical v1 snapshot was preserved:

- Historical `database/studio/KlopCoreDB.db` SHA-256:
  `e5c494f90d02e284ea85419a9322fab214d48db386bfbbc6919c20e49d35b96f`
- Rebuilt temporary snapshot SHA-256:
  `576a5f8bd31925a2a880916d51b03866c15b9a24d888849dda26ccff2f02a5cc`

The database builder’s historical source hashes in
`database/studio/VERSION_MANIFEST.json` were stale; they have been refreshed
from the current SQL/source files while retaining the historical database
checksum. The generated database differs at the byte level because its stored
SQLite schema SQL uses LF line endings, while the historical artifact stores CRLF.
After normalizing only those line endings, all 28 schema objects and every row
in all 18 tables match. There is no semantic schema/data diff and no schema
adjustment was made. Source-file manifest hashes match; CI rebuilds in a
temporary directory, validates the regenerated database, compares its
schema/data and source manifest, and checks that no tracked source or historical
artifact changed.

## Verified behavior

Existing and new tests cover key lifecycle/constant-time authentication,
unknown-permission denial, 401/403/503 outcomes, protected Development
OpenAPI, safe service-account/configuration metadata, audit
commit/rollback/append-only behavior, SQLite parameterization and foreign keys,
and isolated operational-log persistence/redaction. The logging tests verify
that malicious correlation IDs, query strings, API-key/auth headers, request
paths, and exception text do not enter persisted request logs; they also verify
bounded drop behavior, failure isolation, and shutdown draining.

## GitHub CI evidence and limitations

Foundation CORE CI run `46411890574` failed with zero jobs. GitHub reported no
failed job logs; this is not attributed to a single cause. Inspection found
wrong `klop-core/` paths and malformed quoting in the workflow's Gitleaks
command. The corrected workflow uses `ubuntu-latest`, `actions/setup-dotnet`
for .NET 10, read-only `contents` permission, and has no deployment step.

Local YAML validation passed, but GitHub execution of this change remains
subject to repository Actions approval. The final-head KLOP CORE CI push run
`46418387745` for `05a28c9de617213f8ede45f9e6d3f7fdd8f7dec3` is
`action_required` and created zero jobs; no remote job outcome is available
until the owner approves Actions. The earlier push run `46416359620` also
created zero jobs and has no failed-job logs, so it does not identify a code or
workflow failure. SQL Server procedure execution, Production behavior,
HTTPS/private-network enforcement, OTLP export, and deployment were not tested.
