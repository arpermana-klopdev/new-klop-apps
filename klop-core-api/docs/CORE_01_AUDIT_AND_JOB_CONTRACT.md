# CORE-01 audit and invoice job contract

**Status: proposal only; no document-processing implementation is enabled.**

Scope: frozen roadmap `KLOP-MVP-3ROADMAPS-FROZEN-20261201`, CORE-01 / S02,
S03, S06 (P0), with dependencies Platform P03/D01 and UI U02. The target
local MVP date is 6 December 2026. The referenced roadmap is
[the issue's source spreadsheet](https://docs.google.com/spreadsheets/d/1KJZGiclZkGTmLcqzMe97CVkMGG_KNucllttM8fIKdME/edit).

## Audited baseline

The audited `main` baseline is commit
[`f969b17aa6179b84d43abb650eff5712aa8316c1`](https://github.com/arpermana-klopdev/new-klop-apps/commit/f969b17aa6179b84d43abb650eff5712aa8316c1)
(1 December 2026). Source links below are pinned to this commit:

- [Core solution and API startup](https://github.com/arpermana-klopdev/new-klop-apps/tree/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/src)
- [Architecture and API contracts](https://github.com/arpermana-klopdev/new-klop-apps/tree/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/docs)
- [Core unit and integration tests](https://github.com/arpermana-klopdev/new-klop-apps/tree/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/tests)
- [Core CI workflow](https://github.com/arpermana-klopdev/new-klop-apps/blob/f969b17aa6179b84d43abb650eff5712aa8316c1/.github/workflows/klop-core-ci.yml)

The baseline is a .NET 10 Clean Architecture service using MVC controllers,
attribute routing, and `MapControllers()`; it does not use Minimal APIs or
`MapPath`. API-key authentication uses `X-API-Key`; the seeded
`KLOP_PLATFORM_APP` service account has type `APPLICATION`. Authorization is
database-backed and denies unmapped permissions by default. The service key
identifies that account, not a tenant or end user. See the pinned
[authentication design](https://github.com/arpermana-klopdev/new-klop-apps/blob/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/docs/AUTHENTICATION_DESIGN.md)
and [authorization matrix](https://github.com/arpermana-klopdev/new-klop-apps/blob/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/docs/AUTHORIZATION_MATRIX.md).
Existing integration tests cover 401, 403, credential-store 503, protected
Development OpenAPI, safe metadata, and API-key behavior. See
[authentication tests](https://github.com/arpermana-klopdev/new-klop-apps/blob/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/tests/KLOP.Core.IntegrationTests/ApiAuthenticationIntegrationTests.cs)
and [authorization tests](https://github.com/arpermana-klopdev/new-klop-apps/blob/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/tests/KLOP.Core.UnitTests/AuthorizationAndArchitectureTests.cs).

Development initializes SQLite `KlopCoreDB` v1. The committed Studio database
is a historical design snapshot, SHA-256
`e5c494f90d02e284ea85419a9322fab214d48db386bfbbc6919c20e49d35b96f`.
SQL Server is HOLD: there is no production connection, schema execution, or
migration. The Worker is a console placeholder which prints that no background
processing is configured. This foundation is not an OCR/AI pipeline.

The repository's validation report records local Core build and test results
for the foundation (34 tests total). For current GitHub evidence, Core CI run
[46699299201](https://github.com/arpermana-klopdev/new-klop-apps/actions/runs/46699299201)
on this task branch is `action_required` with zero jobs, so it provides no
Core test result. Main run
[46690701532](https://github.com/arpermana-klopdev/new-klop-apps/actions/runs/46690701532)
passed its general KLOP CI jobs, but it does not run the Core-only workflow.
This PR's results must therefore be reported from local commands and/or a
Core CI run that actually executes jobs; no remote Core pass is claimed.

## Proposed v1 HTTP contract

The [OpenAPI document](openapi/document-jobs-v1.yaml) is the normative draft
for a synthetic `INVOICE` workflow. It specifies:

- Service-only `POST /api/v1/document-jobs` with `Idempotency-Key`; the body
  references an opaque `documentId` already registered to private storage.
  File upload/intake is not part of this proposal.
- Return `202 Accepted`, `jobId`, and a `Location` status URI only after the
  database transaction durably commits the job, initial transition,
  idempotency record, and outbox row. A retry of the same scoped key and
  fingerprint returns the same job; reuse with a different fingerprint is 409.
- Tenant-scoped `GET /api/v1/document-jobs/{jobId}`. A nonexistent and a
  cross-tenant job both return 404. Expose status and safe error codes, never
  raw provider details, prompts, extracted sensitive content, or stack traces.
- A private output reference on completed jobs and
  `GET /api/v1/document-jobs/{jobId}/output`, which rechecks tenant and
  `document-output.read` permission. A reference is opaque, not a bearer
  capability; no public object URL or storage key is returned.
- Bounded RFC Problem Details. Missing/invalid authentication is 401;
  authenticated permission denial is 403. Expected client errors include
  400, 404, 409, 413, 415, 422, and 429; infrastructure unavailability is
  503. Details are capped, sanitized, and never expose internal exception data.

### Trusted identity boundary

Every proposed route requires both the existing service API key and a
Platform-issued signed identity assertion. A future verifier must validate
signature, issuer, audience, expiry/not-before, and service-account binding.
The verified claims supply tenant and actor IDs; request JSON and caller-chosen
headers cannot override them. The current code has no such verifier, and an API
key alone identifies only a service account, not an end user or tenant. Until a
verified context is available, the routes must fail closed and remain
unregistered. The Platform remains the sole browser-facing gateway. The
proposed API-key permission codes are `document-job.create`,
`document-job.read`, and `document-output.read`; existing deny-by-default
authorization behavior is preserved.

## State and delivery contract

Allowed lifecycle:

```text
QUEUED -> RUNNING -> WAITING_RETRY -> QUEUED -> RUNNING -> ...
                   -> REVIEW_REQUIRED
                   -> COMPLETED
                   -> FAILED
```

`REVIEW_REQUIRED`, `COMPLETED`, and `FAILED` are terminal for this MVP.
`RUNNING` may return to `QUEUED`/`WAITING_RETRY` during lease recovery.
Transitions are validated and appended transactionally with the state change.
Retries use a bounded attempt count, scheduled availability, and bounded
backoff with jitter; exhausted attempts become `FAILED`. A review outcome is
not a processing failure.

Workers claim jobs using a short transaction and a unique lease token plus
expiry. Every heartbeat and completion is a compare-and-set on the current
token and job state. On process loss, an expired lease is recovered and a
transition/outbox record is committed before another attempt. The outbox
publisher and worker delivery are **at least once**: duplicates are expected.
Consumers must be idempotent by job/stage/version and tolerate replay. The
design does not claim exactly-once execution across SQLite, a broker, external
AI services, or object storage.

Creation writes job, idempotency scope/fingerprint, initial transition, audit
record, and outbox message in the same commit. A publisher can retry delivery
until acknowledged; acknowledging before durable delivery is forbidden.
Workers persist results and state transitions transactionally where possible,
and use provider request IDs or idempotent output keys when available. External
side effects can still be repeated after a crash.

## Dependencies and non-goals

Platform P03/D01 must establish authenticated service integration and trusted
identity propagation; UI U02 can only use the Platform gateway and cannot call
Core directly from a browser. Private document storage, local fixtures,
S3/Azure adapters, OCR/AI adapters and recorded fixtures, canonical invoice
validation, XLSX mapping/export, and formula-injection safeguards are future
dependencies, not delivered here. SQL Server remains HOLD. No live cloud,
deployment, credentials, or real tenant data are used. Acceptance gates remain
NOT PASS until independently exercised.

The schema design is recorded separately in
[SQLITE_V2_INVOICE_PROPOSAL.md](SQLITE_V2_INVOICE_PROPOSAL.md). The v1 schema,
manifest, and Studio snapshot are intentionally unchanged.
