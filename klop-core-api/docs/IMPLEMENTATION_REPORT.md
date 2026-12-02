# Implementation report

**KLOP CORE document-management v1.1 — DRAFT / OWNER REVIEW REQUIRED**

The original foundation audit remains the baseline record. Owner-approved v1.1
adds working document intake, grouping, immutable versions, per-version review,
private storage and scoped configuration under `klop-core-api/`. Upload,
approval and version creation do not create or dispatch processing jobs. The
separate Run contract is future-only; no job, outbox, OCR/AI or invoice output
pipeline is enabled. Detailed routes, migration design, trust boundaries and
local UAT guidance are in `DOCUMENT_MANAGEMENT_V1_1.md`.

## Reconciled foundation

- Independent `KLOP.Core.sln`, .NET 10 dependency boundaries, MVC controller
  routing, Development SQLite, parameterized named queries, and SQL Server
  Dapper stored-procedure contracts held as proposals.
- Service API-key verification uses SHA-256 hashes and constant-time compare;
  authentication checks active, expiry, and revocation state. Database-backed
  permissions deny unknown grants. See `ApiKeyAuthenticator.cs` and
  `PermissionAuthorizationHandler.cs`.
- Swagger/OpenAPI requires a valid key in Development. Missing/invalid
  credentials return 401, permission denials 403, and credential-store
  failures 503 (`ApiKeyAuthenticationHandler.cs`).
- Operational HTTP request logs are Development-only, allowlisted, persisted
  through `ApplicationLogRepository` and the existing named Dapper query, and
  buffered with a 512-record drop-newest policy. Raw request URLs, headers,
  exceptions, and arbitrary structured properties are not persisted or emitted
  by the custom request event. Audit and security records remain separate.
- The architecture validator enforces project references, controller setup,
  attribute routes, and rejection of Minimal API methods including `MapPath`.

## Evidence references

- `src/KLOP.Core.Api/Program.cs:26-31,33-46,48,91-123` configures safe console
  logging, gates database logging to Development, and uses controller routes.
  `scripts/validate-architecture.ps1:5-54` checks project direction, forbidden
  mapping methods, and attribute-routed controllers.
- `src/KLOP.Core.Api/Authentication/ApiKeyAuthenticationHandler.cs:75-123`
  specifies 401/503 responses and restricts persisted key identifiers to
  32-character hexadecimal values. `ApiKeyAuthenticator.cs` verifies key
  lifecycle/hash and resolves database permissions (`src/KLOP.Core.Application/Features/Identity/ApiKeyAuthenticator.cs:11-55`).
  Unit tests are in `tests/KLOP.Core.UnitTests/ApiKeyAuthenticatorTests.cs:12-76`
  and `tests/KLOP.Core.UnitTests/AuthorizationAndArchitectureTests.cs:15-83`.
  API outcomes, malformed-ID redaction, safe metadata, and protected OpenAPI
  are covered by `tests/KLOP.Core.IntegrationTests/ApiAuthenticationIntegrationTests.cs:22-169`.
- `src/KLOP.Core.Api/Logging/OperationalRequestLogFactory.cs:16-100` is the
  request-field allowlist; `OperationalLogBuffer.cs:7-98` defines bounded
  enqueue, isolation, and shutdown; `src/KLOP.Core.Infrastructure/Persistence/ApplicationLogRepository.cs:10-49`
  uses Dapper and the named SQL query. Regression tests for redaction,
  backpressure, failure isolation, and shutdown are in
  `tests/KLOP.Core.UnitTests/OperationalRequestLoggingTests.cs:16-82`;
  database persistence is covered by
  `tests/KLOP.Core.IntegrationTests/SqliteFoundationTests.cs:161-220`, and
  request-level redaction by
  `tests/KLOP.Core.IntegrationTests/ApiAuthenticationIntegrationTests.cs:171-213`.
- `tests/KLOP.Core.IntegrationTests/SqliteFoundationTests.cs:16-293` also
  covers SQLite FK/integrity checks, query parameterization, separate audit
  commit/rollback, and configuration metadata safety. The reports distinguish
  these local checks from Production and SQL Server behavior, which remain
  unverified.

## Validation evidence and original CI incident

CORE CI run `46411890574` at foundation commit
`c75a5d5bec0792eea96721412e1eb6c85f3a7132` failed with zero jobs. The workflow
run reported `total_jobs=0`; GitHub returned “No failed jobs found”, so that
incident cannot be attributed to one root cause. Inspection found the workflow
watched and executed paths under `klop-core/` instead of `klop-core-api/`, and
the Gitleaks `run:` scalar was invalid YAML. Local validation and later
repository CI outcomes are recorded in `VALIDATION_REPORT.md`.

The v1.1 implementation is verified by the Release build and all 44 Core tests
recorded in `VALIDATION_REPORT.md`, including migration-backed document
management, multi-item partial uploads, idempotency, version/review isolation,
tenant scoping and absence of processing-job tables. The architecture validator
passes with abstract controller helpers excluded from its controller-only
attribute-route check. Both OpenAPI YAML documents parse locally. Remote CI is
not a pass: the latest available Core run is `action_required` with zero jobs.

## Known gaps and HOLD items

- SQL Server runtime connectivity, procedure execution, production
  provisioning, and deployment are unverified and remain HOLD.
- Private-network restrictions, TLS termination, and trusted-proxy HTTPS
  configuration are deployment prerequisites; a static key does not prove
  network identity. They are not represented as implemented controls.
- Platform-to-CORE integration is not implemented. Future contract requires
  actor and tenant context derived from an authenticated Platform session,
  separate keys per role, approved secret storage, HTTPS, and private network.
- OTLP has no exporter configured. Log retention/deletion, dynamic database
  logging overrides, admin credential/log endpoints, and general-purpose
  application-event ingestion are not implemented.
- No SQLite schema adjustment was needed; the historical v1 snapshot is kept.
  Any generated-byte difference, schema/data comparison, and both hashes are
  recorded in `VALIDATION_REPORT.md`.

No Platform API, frontend, Platform Database Studio snapshot, FROZEN baseline,
or existing Platform CI was changed. No live SQL Server, external service,
SMTP, production credential, deployment, or real tenant data was used.
