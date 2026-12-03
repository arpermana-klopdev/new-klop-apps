# Document Management UI implementation report

## Status

**Source-level UI: implemented as a protected, capability-gated workspace. Platform integration: blocked by missing tenant-scoped gateway operations.** The workspace does not claim production acceptance, end-to-end acceptance, or a PASS. The 6 Dec 2026 MVP date remains a target.

The task branch already contains current `main`; no additional merge was required. Changes are scoped to `klop-next_ui/`.

## Screen and route map

| Route / view | Behavior |
| --- | --- |
| `/documents` | Lazy-loaded inside the existing authenticated `AppShell`; Documents appears in the shared navigation. |
| All Documents | Search and type/status filters are disabled until authorized tenant records and API-provided catalogs exist. No document rows, totals, or empty-dataset claim are fabricated. |
| Document Groups | Explains that group listing, edits, and membership are unavailable; no records or mutations are presented. |
| Upload History | Does not claim persisted history. It states that only actual outcomes from a future current-session upload could be shown. |
| Upload PDFs | Disabled until a published tenant upload policy and Platform intake gateway are available. |
| Manual Run | Disabled; upload/review do not trigger processing, and no Platform Run contract or durable Core job is verified. |

Tabs support pointer, focus, arrow-key, Home, and End navigation. Existing shared theme and responsive shell styles are used.

## Contract coverage

`src/features/documents/api.ts` defines feature view models and an injectable `DocumentManagementApi` boundary for tenant document lists/details, API-sourced types and upload policy, intake outcomes, groups/membership, immutable versions, exact-version private PDF bytes, and per-version review decisions. The default production adapter rejects with a typed `503` unavailable error and makes no HTTP request. No Run operation is defined.

The feature deliberately does not use Core service permissions, generate a Platform assertion, send a tenant header, call Core, access S3, or store document bytes/tokens. No document paths were added to `openapi.yaml` or generated `src/api/schema.d.ts`; `npm run api:types` regenerated the existing types without a diff.

### Existing, related Platform routes (not substitutes)

The published Platform OpenAPI and controllers expose:

- `GET /api/v1/tenants/mine` and `GET /api/v1/tenants/{tenantId}/permissions`. These are tenant membership/context APIs, not a document-specific capability contract or active-tenant selection in `AuthContext`.
- `GET /api/v1/platform/legal-documents/permissions`, `GET /api/v1/platform/legal-documents`, `GET /api/v1/platform/legal-documents/{legalDocumentId}`, `POST /api/v1/platform/legal-documents`, draft update/preview, submit, approve, publish, and archive routes. These administer Platform legal Terms, not tenant business documents.
- `GET /api/v1/public/legal/terms/current` and `GET /api/v1/public/legal/terms/{documentVersionId}/file`. These serve published registration Terms, not private tenant document previews.

The Core service OpenAPI (`klop-core-api/docs/openapi/document-management-v1.yaml`) is service-only and is not a browser contract. Its private service-key and verified Platform-identity requirements must not be bypassed by the UI.

### Missing Platform gateway operations

The current Platform controller inventory and UI-published OpenAPI contain **no tenant-scoped Document Management routes**. In particular, they lack:

1. Tenant document capability discovery, including authoritative read/upload/group/review permissions and any enabled-policy state.
2. Tenant-scoped document type catalog and published upload limits/policy.
3. Paginated document list with supported filters and document detail, exact-version metadata, and append-only review history.
4. Multi-PDF intake with per-file type/group association, idempotency, and authoritative success/duplicate/partial/failure outcomes.
5. Private authenticated bytes for an exact document version.
6. Document group list/detail/create/update and add/remove membership with conflict/version semantics.
7. New immutable document version upload and exact-version approve/reject decisions with reason and policy enforcement.
8. Persisted upload history (so the UI can only describe current-session outcomes, and currently has none).
9. A Platform Run contract. The Core v1.1 document-management package also explicitly excludes processing jobs, Run, OCR/AI, and a worker.

`GET /api/v1/tenants/{tenantId}/permissions` cannot be treated as document authorization without a published, authoritative mapping and document capability contract. An active tenant selector is also not present in the authenticated profile context used by this UI.

## Proposed Platform contract (proposal only; not published)

Before enabling actions, Platform should publish and authorize tenant-scoped operations for:

- capability discovery, document types, and upload policy;
- paginated documents, details/versions/review history, and private exact-version preview bytes;
- multipart upload intake with an idempotency key and per-file outcomes; an optional persisted history endpoint if the product requires durable history;
- group list/detail/create/update and membership add/remove with optimistic concurrency;
- append-only decisions against an exact version, with reason and server policy.

The actual paths, DTOs, permission names, paging rules, upload limits, concurrency tokens, and error semantics must be approved and generated from the real Platform contract before wiring the adapter. Do not copy the Core routes into the browser API. Do not add a Run UI request until both an approved Platform operation and durable Core job implementation exist.

## Capability gates and safety

- Authentication continues through the existing route guard, shell, and Axios session-renewal client.
- With no active tenant/document capability contract, the page displays the missing dependency; document filters and mutating actions remain disabled.
- No request is made using an arbitrary tenant ID. No Core, storage, or public-file URL is contacted.
- No upload, approval, preview, or polling is simulated. The unavailable adapter is explicit and fail-closed.
- Upload policy, review permissions, history, and document records are not hardcoded.
- Manual Run remains disabled and cannot be triggered automatically by upload or review.

## Tests and validation

Commands were run from `/home/runner/work/new-klop-apps/new-klop-apps/klop-next_ui`:

| Command | Result |
| --- | --- |
| `npm ci` | Exit 0; 318 packages installed, 319 audited, 0 vulnerabilities reported. |
| `npm run api:types` | Exit 0; generated schema matched `openapi.yaml` with no diff. |
| `npm run typecheck` | Exit 0. |
| `npm test -- tests/DocumentsPage.test.tsx tests/modules.test.ts` | Exit 0; 8 tests passed before the additional signed-out route test was added. |
| `npm test` | Exit 0; 112 tests passed across 17 files. |
| `npm run build` | Exit 0. Vite emitted upstream Zod annotation-position warnings and removed those annotations from the bundle. |

Focused tests cover route/module registration, disabled capability-gated actions, absence of records and HTTP calls, tab accessibility, current-session-only upload-history wording, and typed unavailable behavior for each production adapter operation. There is no Document Management browser E2E test. The existing E2E suite covers authentication/Terms PDF flows, not this unavailable feature; it was not run as an unrelated suite.

The following workflow tests cannot truthfully be exercised until Platform publishes the gateway: upload-policy validation and mixed server outcomes/idempotent retry, group mutations and optimistic conflicts, version/review lifecycle, exact-version authenticated PDF cancellation/object-URL cleanup, tenant-switch private-cache isolation, and endpoint-specific 401/403/404/409/413/503 handling. The implementation therefore does not pretend these workflows are operational or back them with fake endpoints.

## Safe local UAT checklist (pending Platform gateway)

Do not use live databases, credentials, cloud services, real customer documents, or production storage. Once a reviewed Platform gateway is available:

- Use only the 11 sample PDFs explicitly authorized for manual local UAT in an approved local environment. Do not copy/reprint them, disclose their contents or filenames, or log file contents.
- Verify tenant and actor isolation, capability denial, tenant switching, request cancellation, and private cache/object-URL cleanup on navigation and logout.
- Confirm upload rules come from the published policy; verify mixed per-file outcomes and exact-request idempotent retry behavior without duplicate submission or processing dispatch.
- Verify groups and membership conflicts against server responses; confirm group membership is not treated as an upload/processing batch.
- Verify immutable version creation, newest-first versions, exact-version private preview, append-only review history, reason requirements, and refresh after review decisions.
- Confirm Run remains unavailable unless both Platform and durable Core contracts are independently verified.

## Acceptance status

**Source validation:** protected workspace, fail-closed unavailable boundary, type generation parity, unit tests, typecheck, and production build are verified.

**Live/API acceptance:** not performed. Tenant document operations and capability discovery are absent from the published Platform contract. No database or live service was accessed, no PDFs were processed, and no E2E/production/FROZEN PASS is claimed.
