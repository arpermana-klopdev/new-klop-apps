# API contracts

Base path: `/api/v1`. Versioning is explicit in the URL segment. Controllers
use attribute routing; request validation and centralized exception handling
return RFC-compatible ProblemDetails. Pagination uses `page` (1-based),
`pageSize` (1-100), `items`, and `totalCount`. Timestamps are UTC.

| Method and route | Authentication / authorization | Response |
|---|---|---|
| `GET /api/v1/system/health` | API key + `system.info.read` | Process health only |
| `GET /api/v1/system/readiness` | API key + `system.info.read` | Ready/NotReady, no infrastructure details |
| `GET /api/v1/system/version` | API key + `system.info.read` | Version and supported environment |
| `GET /api/v1/service-accounts/me` | Valid API key | Safe service-account metadata |
| `GET /api/v1/configurations` | API key + `configuration.read` | Paginated configuration metadata only |

Missing/invalid credentials return 401; missing permission returns 403. No
anonymous routes, permissive CORS, mutation endpoints, or business processing
routes exist. Swagger UI/OpenAPI is only available in Development, with a
valid API key.

Platform-to-CORE integration is not implemented. Any future caller contract
must carry actor and tenant context derived from an authenticated Platform
session, use distinct service keys by role, and keep key material in an approved
secret store over HTTPS and a private network. CORE must not trust a
client-supplied tenant value as proof of identity.

## Proposed invoice document jobs (not implemented)

The draft contract is in [OpenAPI](openapi/document-jobs-v1.yaml). It proposes
service-only `POST /api/v1/document-jobs` and
`GET /api/v1/document-jobs/{jobId}` operations, plus an authorized private
output read. It does not add controllers, DTO assemblies, or routes to this
foundation. The endpoint accepts only an opaque, already-registered
`documentId`; file intake and storage are separate future work.

Every request requires the existing API-key authentication and a verified,
Platform-issued identity assertion. The assertion must be cryptographically
validated for issuer, audience, signature, and lifetime and bound to the
authenticated service account. Tenant and actor identifiers are derived only
from its verified claims. They are never accepted from the request body or
headers as unverified values. The current API has no assertion verifier or
tenant context, so these proposed routes must remain disabled until that trust
boundary exists. The Platform remains the only browser-facing gateway.

Creation is accepted only after one durable transaction commits the job,
initial transition, idempotency record, and outbox message; then return 202
with `Location` and `jobId`. Idempotency is scoped to verified tenant, actor,
and operation: the same key and request fingerprint returns the same job; a
different fingerprint returns 409. Job reads are tenant-scoped; return 404
for an unknown or other-tenant job. Missing/invalid credentials return 401,
and authenticated callers without the relevant database-backed permission
return 403. Problem responses are bounded and omit internal exception,
storage, OCR, and provider details.

See [CORE-01 audit and job contract](CORE_01_AUDIT_AND_JOB_CONTRACT.md) for
the state, lease, retry, crash recovery, outbox, and at-least-once delivery
invariants. These are design requirements, not implemented behavior.
