# API contracts

Base path: `/api/v1`. Versioning is explicit in the URL segment. Controllers
use attribute routing; validation and centralized exception handling return
bounded RFC Problem Details. Timestamps are UTC.

## Foundation routes

| Method and route | Authentication / authorization | Response |
|---|---|---|
| `GET /api/v1/system/health` | API key + `system.info.read` | Process health only |
| `GET /api/v1/system/readiness` | API key + `system.info.read` | Ready/NotReady, no infrastructure details |
| `GET /api/v1/system/version` | API key + `system.info.read` | Version and supported environment |
| `GET /api/v1/service-accounts/me` | Valid API key | Safe service-account metadata |
| `GET /api/v1/configurations?page=1&pageSize=50` | API key + `configuration.read` | Paginated configuration metadata only |

Missing/invalid credentials return 401; missing permission returns 403. No
anonymous routes, permissive CORS, or processing/job routes exist. Swagger
UI/OpenAPI is only available in Development, with a valid API key.

## Implemented document management

These service-only MVC routes are active in v1.1. Every operation requires the
existing service API key, its listed permission, and a valid Platform-signed
identity assertion. Tenant and actor come only from the verified assertion;
no route accepts a tenant ID. A caller with permission but without a verified
actor/tenant gets 401, and a platform-only actor cannot access tenant data.

| Method and route | Permission | Contract |
|---|---|---|
| `GET /api/v1/document-types` | `document.read` | Active seeded document types |
| `GET, POST /api/v1/document-groups` | `document.read`, `document.group.manage` | List or create groups |
| `GET, PUT /api/v1/document-groups/{groupId}` | `document.read`, `document.group.manage` | Tenant-scoped detail/update; update uses `expectedRowVersion` |
| `PUT, DELETE /api/v1/document-groups/{groupId}/documents/{documentId}` | `document.group.manage` | Add/remove tenant-scoped membership |
| `GET /api/v1/documents?groupId=...` | `document.read` | List documents, optionally within a group |
| `POST /api/v1/documents/uploads` | `document.upload` | Multipart multiple-PDF upload with `Idempotency-Key`; returns batch and per-item outcomes |
| `GET /api/v1/documents/{documentId}` | `document.read` | Tenant-scoped document metadata |
| `GET /api/v1/documents/{documentId}/versions` | `document.read` | Immutable versions, newest first |
| `POST /api/v1/documents/{documentId}/versions` | `document.upload` | Add a version with expected-current-version and `Idempotency-Key` |
| `GET /api/v1/documents/{documentId}/versions/{versionNumber}` | `document.read` | Version metadata without private storage reference |
| `GET /api/v1/documents/{documentId}/versions/{versionNumber}/content` | `document.read` | Authorized private download; `Cache-Control: private, no-store` |
| `GET /api/v1/documents/{documentId}/versions/{versionNumber}/reviews` | `document.read` | Immutable, version-specific decision history |
| `POST /api/v1/documents/{documentId}/versions/{versionNumber}/review` | `document.review` | Approve/reject exact pending version; policy version is selected server-side |
| `GET /api/v1/document-configurations/{scope}/{type}/{key}` | `document.configuration.read` | Read configuration version history |
| `GET /api/v1/document-configurations/{scope}/{type}/{key}/versions/{version}` | `document.configuration.read` | Read one exact version |
| `POST /api/v1/document-configurations/{scope}/{type}/{key}/drafts` | `document.configuration.manage` | Validate and save a new or optimistic-concurrency draft |
| `POST /api/v1/document-configurations/{scope}/{type}/{key}/versions/{version}/publish` | `document.configuration.manage` | Validate and publish an immutable version |
| `GET /api/v1/document-configurations/effective/{type}/{key}` | `document.configuration.read` | Tenant effective configuration; tenant override wins over platform default |

`scope` is `TENANT` or `PLATFORM` and must match the verified identity scope;
the tenant reference itself is never supplied in a URL, query, header, or
body. Tenant configuration can override only supported scoped values.
Published versions cannot be edited; draft validation is bounded and rejects
unknown configuration types, keys, fields, and document-type codes.

Uploads accept at most ten files, with count and byte limits further controlled
by the active published upload policy. PDFs are checked for allowed media type,
`.pdf` filename extension, `%PDF-` signature, SHA-256, and bounded size.
Mixed-validity batches return `COMPLETED`, `PARTIAL`, or `FAILED` plus a safe
per-item code; invalid entries do not stop valid items. Tenant-scoped duplicate
content is reported as `DUPLICATE`, not as an implicit revision. Idempotency
keys are scoped to tenant and actor; matching fingerprints replay the batch,
while mismatches return 409. Object-storage references and local paths are
never returned.

Upload batch is an intake record, document groups are business organization,
and future processing jobs are a separate concept. Upload, group membership,
version creation, and review do not create or dispatch jobs. A new version
always starts `PENDING_REVIEW`; prior versions and decisions remain available,
and approval does not transfer to later versions.

## Future manual Run / processing jobs (not implemented)

The design-only contract is in [OpenAPI](openapi/document-jobs-v1.yaml).
There is no current Run endpoint, job table, outbox, worker, OCR, AI, canonical
invoice, or generated output implementation. When separately approved, an
explicit manual Run must target one exact approved `DocumentVersionId`, verify
tenant and permission, snapshot effective policy/profile/model/schema/mapping
versions, apply idempotency, and commit job, initial transition, audit, and
outbox before returning 202 with `Location`. No upload or approval request may
implicitly invoke Run.

The implemented assertion verifier establishes the trust boundary for
document-management routes. Future job routes must use the same
issuer/audience/signature/lifetime and service-account binding; a static key
alone is not tenant identity. See
[CORE-01 audit and job contract](CORE_01_AUDIT_AND_JOB_CONTRACT.md) for the
future lifecycle, lease, retry, crash recovery, and at-least-once delivery
invariants.
