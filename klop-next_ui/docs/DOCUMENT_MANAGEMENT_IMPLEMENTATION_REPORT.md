# Document Management UI implementation report

## Status

**Source-level UI: implemented as a protected, capability-gated workspace. Platform integration: blocked by missing tenant-scoped gateway operations.** The workspace does not claim production acceptance, end-to-end acceptance, or a PASS. The 6 Dec 2026 MVP date remains a target.

The task branch already contains current `main`; no additional merge was required. Changes are scoped to `klop-next_ui/`.

## Screen and route map

| Route / view | Behavior |
| --- | --- |
| `/documents` | Lazy-loaded inside the existing authenticated `AppShell`; Documents appears in the shared navigation. |
| All Documents | Reusable list supports adapter-backed search, type/status/group filters, server paging, loading/retry/error/empty states, and detail selection. No client-side total or record is fabricated. |
| Document Groups | Reusable group list/create/edit/detail and add/remove membership flows use adapter data and recover from stale `409` edits by refreshing authoritative groups. |
| Upload History | Shows only outcomes returned by uploads in the current mounted session; explicitly states that persisted history is unavailable. |
| Upload PDFs | Reusable multi-PDF upload validates server-provided MIME/count/size limits, per-file types and optional group, prevents repeat submission while pending, retains idempotency keys for exact retries, and renders actual per-file outcomes/errors. |
| Document detail | Loads adapter-provided metadata, newest-first versions and review history; selects an exact version for private PDF Blob preview, supports explicit new-version upload and reasoned per-version approve/reject with authoritative refresh. Blob URLs are revoked and preview requests canceled on scope changes/unmount. |
| Manual Run | Disabled; upload/review do not trigger processing, and no Platform Run contract or durable Core job is verified. |

Tabs support pointer, focus, arrow-key, Home, and End navigation. Existing shared theme and responsive shell styles are used.

## Contract coverage

`src/features/documents/api.ts` defines feature view models and an injectable `DocumentManagementApi` boundary for tenant document lists/details, API-sourced types and upload policy, intake outcomes, groups/membership, immutable versions, exact-version private PDF bytes, and per-version review decisions. `DocumentManagementWorkspace` exercises the available adapter path with an explicit actor/tenant context seam; it is injected by tests only. The production `/documents` route derives the actor from authenticated `AuthContext`, offers only server-returned tenant memberships, and always uses the unavailable adapter until Platform publishes the gateway. Missing, false, or failed capabilities deny access. The default adapter rejects with a typed `503` unavailable error and makes no HTTP request. No Run operation is defined.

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
- With no active tenant/document capability contract, the production page displays the missing dependency; document filters and mutating actions remain disabled. Reusable workflows are enabled only by an injected adapter and trusted context seam, exercised with test-only synthetic data.
- The production actor is sourced from `AuthContext`; tenant choices come from the authenticated `/tenants/mine` response. The selected tenant and actor scope every feature query; tenant lookup requests are abortable.
- No request is made using a client-invented identity or arbitrary tenant ID. No Core, storage, or public-file URL is contacted.
- No production upload, approval, preview, or polling is simulated. The unavailable adapter is explicit and fail-closed; upload outcomes and review history are only rendered from adapter responses.
- Upload policy, review permissions, history, and document records are not hardcoded.
- Manual Run remains disabled and cannot be triggered automatically by upload or review.

## Tests and validation

Commands were run from `/home/runner/work/new-klop-apps/new-klop-apps/klop-next_ui`:

| Command | Result |
| --- | --- |
| `npm ci` | Exit 0; 318 packages installed, 319 audited, 0 vulnerabilities reported. |
| `npm run api:types` | Exit 0; generated schema matched `openapi.yaml` with no diff. |
| `npm run typecheck` | Exit 0 on the final implementation. |
| `npm test -- tests/DocumentsPage.test.tsx` | Exit 0; 25 workflow tests passed. |
| `npm test` | Exit 0; 133 tests passed across 17 files. |
| `npm run build` | Exit 0. Vite emitted upstream Zod annotation-position warnings and removed those annotations from the bundle. |

Focused synthetic-adapter tests cover route/module registration, production fail-closed behavior and no document HTTP calls, capability denial, API-backed filters and server paging, upload policy and idempotent retry across dialog close/reopen, mixed actual per-file outcomes, group create/edit/detail/membership and stale-conflict recovery, exact-version PDF preview and Blob cleanup, new-version upload, tenant-scope cancellation/isolation, and `401`/`403`/`404`/`409`/`413`/`503` errors. Test adapters and synthetic records exist only in `tests/`; they are not imported by the production module or bundle.

There is no Document Management browser E2E or screenshot artifact; existing E2E coverage is for authentication/Terms PDF flows. The reusable interaction paths are exercised through synthetic component tests with an injected adapter; live acceptance remains blocked until Platform publishes the contract. These tests do not establish that the corresponding operations are available in production.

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
