# Platform Administration UI Implementation Report

**Report date:** 2026-12-07
**Scope:** `klop-next_ui/` only
**Condition:** Partial UI enhancement; backend-dependent modules and platform-context authorization remain blocked.

## A. Executive Summary

The existing UI shell and route registry now present the requested Platform Administration, Configuration, and Operations & Monitoring navigation groups. The account-scoped `/tenants` workspace remains separate from the proposed global Tenant Management route. The dashboard no longer uses `getMyTenants` or displays account memberships as platform metrics; it shows registration summaries only after the existing server permission is verified and marks all unsupported metrics unavailable.

Core Setup now has one structured page covering document, processing, and service configuration. All Core settings remain explicitly unavailable; no Core API, database, storage, or cloud service is called by the browser. Existing registration and Platform Setup integrations were retained.

The source baseline was local `main` at `f969b17`; GitHub `main` was 19 commits ahead at `7f99ddd`. The scoped UI comparison showed no pre-existing local UI edits. The uncommitted changes elsewhere in the repository were left untouched. GitHub Issue #38 and PR #35's discussion were reviewed. PR #35 remains unchanged. The linked frozen roadmap spreadsheet could not be read because Google returned HTTP 401, so its full v1.1 scope could not be independently checked.

This is not a full Platform Administration implementation, full-stack MVP PASS, or production-ready release. The current authenticated profile contains no server-derived platform context or global permission catalog. Global directories, platform-wide metrics, system health, activity feeds, and Core configuration gateway contracts are also absent. Those omissions are recorded below rather than simulated.

## B. Existing Component Reconciliation

### Reused

- Existing `AppShell`, logo, theme, profile menu, responsive sidebar, and shared UI components.
- Existing module registry and lazy route setup.
- Existing registration permission query, guard, summary API, and PERSONAL/ORGANIZATION registration pages.
- Existing Platform Setup landing and Registration Setup, Master Data, Legal Documents, Role & Permission Matrix, Notification Management, and System Configuration components.
- Existing `UnavailablePage` for unsupported directory and operational routes.
- Existing account-scoped tenant and tenant-member pages remain available at their prior routes.

### Modified files

- `src/app/App.tsx` — added routes to the existing shared unavailable page and Core Setup.
- `src/app/modules.ts` — organized the current module registry under the requested navigation groups and clarified global vs account-scoped tenant entries.
- `src/components/AppShell.tsx` — grouped the sidebar and made unsupported entries non-interactive; registration navigation remains permission-gated.
- `src/features/dashboard/DashboardPage.tsx` — replaced account membership cards with unavailable-safe platform metrics and permission-gated registration summaries.
- `src/features/setup/PlatformSetupPages.tsx` — added Core Setup structure inside the existing setup feature directory.
- `src/features/unavailable/UnavailablePage.tsx` — documented missing contracts for the new global and operational modules.
- `tests/AppShell.test.tsx`, `tests/DashboardPage.test.tsx`, `tests/PlatformSetupPages.test.tsx`, `tests/modules.test.ts` — updated and added focused regression coverage.

### New files

- `docs/PLATFORM_ADMIN_UI_IMPLEMENTATION_REPORT.md` — this requested consolidated report; added inside the existing documentation directory.

No directories were created. No API client, generated OpenAPI type, backend, database, or environment file was changed.

## C. Navigation and Route Matrix

| Module | Existing route | Final route | Required permission | Status |
|---|---|---|---|---|
| Overview | `/` | `/` | No general platform-context permission contract exists; registration data separately requires `platform.registrations.read` | PARTIAL |
| Global Tenant Management | None | `/platform/tenants` | No global tenant permission/API contract | UI READY — BACKEND REQUIRED; unavailable page |
| User Management | `/users` | `/users` | No global user permission/API contract | UI READY — BACKEND REQUIRED; unavailable page |
| Platform Administrators | None | `/platform/administrators` | No administrator/role assignment permission contract | UI READY — BACKEND REQUIRED; unavailable page |
| Registration Center | `/registrations` | `/registrations` | `platform.registrations.read`; verified by existing API guard | IMPLEMENTED, subject to API-supported fields |
| Platform Setup | `/platform-setup` and existing child routes | Unchanged | Existing per-module API permission checks where provided | PARTIAL |
| Core Setup | None | `/core-setup` | No Core configuration capability contract | UI READY — BACKEND REQUIRED |
| Processing Monitor | None | `/processing-monitor` | No job-read permission/API contract | BLOCKED; unavailable page |
| System Health | None | `/system-health` | No authorized dependency-health permission/API contract | BLOCKED; unavailable page |
| Audit Logs | `/audit-logs` | `/audit-logs` | No cross-module audit-read permission/API contract | BLOCKED; unavailable page |
| Security Logs | `/security-logs` | `/security-logs` | No security-event permission/API contract | BLOCKED; unavailable page |
| Account-scoped tenants | `/tenants` | Unchanged | Existing Platform API authorization | IMPLEMENTED; not a global directory |
| Tenant members | `/members`, `/tenants/:tenantId/members` | Unchanged | Existing tenant permissions and Platform API authorization | PARTIAL; directory listing API is absent |

Unsupported sidebar entries are text with an unavailable status rather than links that imply an implemented capability. Existing account-scoped navigation remains distinct from global platform directory routes.

## D. Backend Requirement Matrix

All endpoint paths and payloads under **Proposed contract** are proposals for Platform API design only. They are not existing routes and have not been added to OpenAPI. Permission names for missing features must be defined by the backend's database-driven authorization catalog; the UI has not introduced role or permission codes.

| Module / feature | Existing API | Missing API requirement / proposed contract | Permission | DB/SP dependency if known | Priority | Status |
|---|---|---|---|---|---|---|
| Authenticated context and platform access | `GET /api/v1/auth/me` returns profile fields; it has no context, role, or permissions | Proposed `GET /api/v1/platform/session-context` returning server-selected `activeContext`, effective `permissions`, and context metadata. Must not derive from user-entered identity or memberships. | Database-driven context and feature permissions; names TBD | KlopPlatformDB; exact objects TBD | P0 | BLOCKED |
| Platform Overview aggregate cards | Registration summary below; no tenant/user/job aggregate | Proposed `GET /api/v1/platform/dashboard/summary`; response contains nullable/available counts for tenant totals/statuses, user totals/statuses, pending registration statuses, and active/failed jobs. Include freshness/source metadata; missing values must remain unknown, not zero. | Dashboard read permission, defined by backend | Platform DB for tenant/user/registration; job source and procedure mapping TBD | P0 | PARTIAL |
| Registration overview | `GET /api/v1/platform/registrations/permissions`, `/summary`, list, detail, and timeline operations exist | Summary supports total, pending email verification, email verified, and pending review by registration type. Approved/rejected aggregates are not in the current summary. Proposed additive status counts with explicit status definitions, if needed. | Existing `platform.registrations.read` | Platform registration data; exact procedure mapping outside UI scope | P1 | PARTIAL |
| Global tenant directory/details | `GET /api/v1/tenants/mine` is account-scoped and must not be used globally | Proposed paginated `GET /api/v1/platform/tenants?search=&type=&status=&pageNumber=&pageSize=`, plus tenant detail. Response fields: tenant code/name/type/status/owner/created date/membership summary and paging metadata. | Database-defined global tenant read permission | KlopPlatformDB; exact tables/procedures TBD | P1 | UI READY — BACKEND REQUIRED |
| Tenant activate/suspend/reactivate | No global tenant lifecycle endpoint | Proposed status transition request with target status, reason, and concurrency token; response returns authoritative new status, version, and audit reference. | Separate database-defined lifecycle permission | KlopPlatformDB; transaction/audit procedure mapping TBD | P1 | UI READY — BACKEND REQUIRED |
| Global user directory/details | No user search, global list, or detail API; tenant invitation accepts a known user ID only | Proposed paginated `GET /api/v1/platform/users` with search/status/verification filters and safe identity, membership, role, created, and optional last-login fields. Detail response must exclude credentials and tokens. | Database-defined user read permission | KlopPlatformDB; exact objects TBD | P1 | UI READY — BACKEND REQUIRED |
| Activate/deactivate user | No global account lifecycle endpoint | Proposed user status transition request with reason and concurrency token; return the authoritative account status and audit reference. | Database-defined user lifecycle permission | KlopPlatformDB; exact procedure mapping TBD | P1 | UI READY — BACKEND REQUIRED |
| Platform administrator directory and detail | Role/permission matrix exists; no administrator directory | Proposed paginated administrator list/detail with identity, current database-defined platform role IDs/names, effective permissions, status, and safe activity references. | Database-defined administrator read permission | KlopPlatformDB; role catalog already surfaced by existing matrix; directory mapping TBD | P1 | UI READY — BACKEND REQUIRED |
| Administrator invite/create/role/status | Existing matrix manages authorized permission grants; no administrator invite or lifecycle API | Proposed invite/create, role assignment by existing role identifier, and activate/deactivate operations. Responses must include current role assignments, concurrency version, and audit reference. Do not accept client-invented roles or permission codes. | Separate database-defined invite, assign, and lifecycle permissions | KlopPlatformDB; transaction/audit dependency TBD | P1 | UI READY — BACKEND REQUIRED |
| Master data | `GET /api/v1/master/tenant-types`, `GET /api/v1/master/organization-types` | Other catalogs, active/inactive management, and approved mutations are missing. Proposed paginated catalog reads and audited draft/approval mutations per catalog. | Existing API auth; management permission contract required | KlopPlatformDB; mapping TBD | P2 | PARTIAL |
| Registration policy | `GET /api/v1/auth/registration-policy` provides effective policy | Platform policy authoring, version/history, approval, and required-document policy management are not available through the UI's current contract. Proposed safe policy read/detail plus draft/validate/submit/approve/history operations. | Database-defined policy permissions | KlopPlatformDB; exact objects TBD | P2 | PARTIAL |
| Legal documents | Existing platform legal document permissions, document list/detail, version and draft workflows are present | Privacy Policy support is not confirmed by the current UI requirements/contracts; verify document-type and scope coverage before enabling it. | Existing `platform.legal_documents.*` permissions returned by API | KlopPlatformDB and protected document storage; backend-owned | P2 | PARTIAL |
| Role & Permission Matrix | Existing access, matrix, history, validation, and save APIs | No additional UI contract identified for the requested centralized database-backed matrix. Keep current validation, concurrency, audit, and security behavior. | Existing matrix access response (`canRead`, `canUpdate`) | KlopPlatformDB; existing Platform API implementation | P1 | IMPLEMENTED |
| Notification Management | Existing permissions, template versions, draft/approval/publish, readiness, channels, and history APIs | Delivery operation and SMTP secret exposure remain out of scope; preserve current safe metadata behavior and do not enable live sending without backend authorization. | Existing `platform.notifications.*` permissions returned by API | KlopPlatformDB/configuration metadata; exact mapping TBD | P2 | PARTIAL |
| System Configuration | Existing access, catalog, request, approval, history, and transition APIs; safe metadata allowlist | HOLD/apply rules and redaction remain authoritative. No new configuration capability required for the retained UI workflows. Confirm runtime/apply behavior with backend owners before enabling changes. | Existing system-configuration access response | Platform DB/configuration store; exact procedure mapping TBD | P1 | PARTIAL |
| Core document configuration | Core document APIs exist behind Core API; browser must not call Core API | Proposed Platform API capability discovery and document-type, upload-policy, review-policy, and document-management configuration list/detail/validate/draft/approval/history contracts. Return safe DTOs, concurrency tokens, and audit references. | Database-defined Core-configuration permissions | Core configuration storage via Platform API → Core API; exact objects/procedures TBD | P0 | UI READY — BACKEND REQUIRED |
| Core processing configuration | No authorized Platform API UI contract for profiles, OCR/AI, prompts, canonical schema, validation, templates, mapping, workflow | Publish individual capability/readiness and configuration contracts only when implemented. No processing, OCR, AI, canonical, or Excel action is proposed as currently available. | Database-defined permission per capability | Core services/configuration store via Platform API; TBD | P2 | BLOCKED |
| Core service readiness | No authorized Platform API readiness contract for S3, Azure Document Intelligence, or Azure AI | Proposed safe readiness response with service identifier, `HEALTHY/DEGRADED/UNHEALTHY/UNKNOWN`, last verified time, and non-sensitive reason code. Never return credentials or private storage references. | Database-defined service-read permission | Platform/Core runtime probes; dependency mapping TBD | P2 | BLOCKED |
| Processing Monitor | No processing batch/job list or history APIs in current UI contract | Proposed paginated job/batch list with status filters, timestamps, entity reference, safe result summary, paging metadata, and aggregate counts. No Run/OCR/AI/Excel mutation until those operations are implemented and authorized. | Database-defined processing read permission | Platform API gateway to Core job store; exact schema/SP TBD | P1 | BLOCKED |
| System Health | Readiness endpoints do not provide the requested authorized dependency inventory to this UI | Proposed authorized health summary for Platform API, Core API, both databases, S3, Azure Document Intelligence, and Azure AI with state and last-verified timestamp only. | Database-defined health read permission | Runtime health probes; no browser DB/service connections | P1 | BLOCKED |
| Audit Logs / recent activity | Existing module-specific histories (e.g. configuration, notification, legal, permission changes); no unified event search | Proposed paginated filterable audit search returning timestamp, actor reference/display name, module, action, entity reference, result, and optional correlation ID. Recent activity should reuse this contract. | Database-defined audit read permission | Platform audit store; exact procedure mapping TBD | P1 | PARTIAL |
| Security Logs | No authentication/security event search API | Proposed paginated security event search for authentication, failed logins, authorization failures, session events, and administrative security changes; redact credential and token material. | Database-defined security log read permission | Platform security/audit store; mapping TBD | P2 | BLOCKED |

## E. Implementation Status

| Module | Status | Notes |
|---|---|---|
| AppShell and navigation grouping | IMPLEMENTED | Existing branding, header, profile, theme and responsive shell retained. Unsupported modules are not rendered as actionable links. |
| Platform Overview | PARTIAL | Account-scoped content removed; verified registration summary shown. Other required metrics, tenant overview, health and activity remain unavailable. |
| Global Tenant Management | UI READY — BACKEND REQUIRED | Separate route uses the shared unavailable page; `/tenants` continues to be account-scoped. |
| User Management | UI READY — BACKEND REQUIRED | Existing unavailable route retained; no fake global directory. |
| Platform Administrators | UI READY — BACKEND REQUIRED | Uses the shared unavailable page; no invented roles or mutations. |
| Registration Center | IMPLEMENTED | Existing separate PERSONAL/ORGANIZATION workflows and permission guard retained. Summary fields are limited to the actual API response. |
| Platform Setup | PARTIAL | Existing modules retained. Their established endpoint permissions, HOLD restrictions, and API limitations remain. |
| Master Data | PARTIAL | Existing tenant and organization type catalogs; no generic catalog management. |
| Registration Policy | PARTIAL | Effective policy/readiness is available; policy administration is not. |
| Legal Documents | PARTIAL | Existing legal document workflows retained; unverified privacy-policy coverage remains a backend clarification. |
| Role & Permission Matrix | IMPLEMENTED | Existing centralized matrix and API authorization workflow retained. |
| Notification Management | PARTIAL | Existing protected workflow retained; no new live delivery capability. |
| System Configuration | PARTIAL | Existing protected workflows and HOLD behavior retained. |
| Core Setup | UI READY — BACKEND REQUIRED | Structured document, processing and service configuration sections; no unsupported operation enabled. |
| Processing Monitor | BLOCKED | No job/batch APIs. |
| System Health | BLOCKED | No authorized dependency health API. |
| Audit Logs | BLOCKED | Existing module-specific histories are not a unified audit search. |
| Security Logs | BLOCKED | No security event API. |
| Platform identity and global route authorization | BLOCKED | Current profile has no authoritative context or general platform permissions contract. Registration remains guarded by its specific existing permission. |

## F. Testing Evidence

| Check | Result |
|---|---|
| `npm ci` | PASS; lockfile install completed; audit reported 0 vulnerabilities. npm reported an install-script approval notice for `esbuild`; no approval was granted. |
| `npm run typecheck` | PASS |
| `npm run api:types` | PASS; generated OpenAPI types remained unchanged. |
| `npm test -- --testTimeout=15000 --maxWorkers=1` | PASS; 15 test files, 109 tests passed, 0 failed, 0 skipped. |
| `npm run build` | PASS; TypeScript build and Vite production build succeeded. Rollup emitted two dependency annotation warnings from Zod; the build completed. |
| ESLint | Not configured in `package.json`; not run. |
| OpenAPI consistency | PASS for generated TypeScript parity; no OpenAPI endpoint was added or modified. |
| Security validation | Existing registration permission guard and session/API behavior regression tests passed in the full suite. No security scanner was run. Global platform-context authorization remains blocked on a missing backend contract. |
| E2E/live integration | Not run; no authorized runtime session or backend UAT was performed. |

## G. Visual Evidence

No before/after screenshots were captured. An authorized Platform Administrator runtime session and verified live Platform API context are unavailable; mocked test renders are not presented as runtime evidence.

## H. Manual UAT Guide

Run only with an owner-authorized local account and approved environment. Do not bypass authentication or use production data.

1. Sign in through the existing login flow; confirm session restoration, profile menu, logout, and theme switching still work.
2. Open Platform Overview. Confirm all unsupported platform totals show an em dash, never zero; confirm no account membership count is presented as a platform metric.
3. With a caller granted `platform.registrations.read`, confirm PERSONAL and ORGANIZATION registration summaries match the API response. Without it, confirm summaries are hidden. Simulate permission API failure and confirm no registration data is displayed.
4. Inspect the sidebar at desktop and mobile widths. Confirm the Platform Administration, Configuration, and Operations & Monitoring groups; unavailable entries are not actionable; Core Setup opens only its structured unavailable catalog.
5. Open `/tenants` and verify it remains account-scoped. Confirm it is not used for global tenant counts or the new global directory.
6. Open `/platform/tenants`, `/users`, and `/platform/administrators`; verify each uses the explicit unavailable state and exposes no fabricated identities or mutations.
7. Open the Registration Center and verify its permission denial, PERSONAL/ORGANIZATION queues, detail, and existing supported review behavior.
8. Open Platform Setup. Verify tenant/organization catalogs are API-backed, the Role & Permission Matrix remains permission-gated, notification/System Configuration workflows preserve their approval, HOLD, and redaction behavior, and legal-document flows use their existing permissions.
9. Open Core Setup. Verify Document Types, Upload Policy, and Review Policy are marked initial priority but unavailable. Confirm no request goes directly to Core API or to AWS/Azure.
10. Open Processing Monitor, System Health, Audit Logs, and Security Logs. Confirm unavailable states and no fabricated status, job, or event records.
11. As a user without a supported feature permission, attempt its direct route. Confirm the module-specific backend permission guard denies data access. Platform-wide context/route denial cannot be accepted until the missing general platform capability contract is implemented.
12. Repeat relevant flows in light and dark themes and at narrow/mobile widths. Record actual API responses and authorization outcomes without credentials, tokens, personal data, or sensitive identifiers.

## I. Remaining Blockers

- Obtain access to the frozen roadmap revision spreadsheet; it returned HTTP 401 during this implementation review.
- Publish a server-derived user-context and general platform permission/capability contract. Until then, a secure generic Platform Administrator route guard and complete permission-driven navigation cannot be implemented without guessing.
- Publish platform-wide dashboard aggregates for tenant/user/registration/job counts, plus authorized health and audit/security event contracts.
- Publish separate global tenant, user, and platform administrator directory/detail/lifecycle APIs; do not substitute `/tenants/mine` or tenant-scoped member operations.
- Publish the Platform API gateway contract for Core document configuration, including Document Types, Upload Policy, and Review Policy. Continue to prohibit direct browser-to-Core/service/database access.
- Confirm backend permission names, denial behavior, database dependencies, stored-procedure mapping, concurrency/audit semantics, and safe response fields for every new capability.
- Complete owner-authorized runtime verification and manual UAT. This report does not claim full-stack acceptance, production readiness, or a full MVP PASS.
- The feature branch `copilot/platform-admin-ui-enhancement` was pushed. Draft PR creation was attempted through both `gh pr create` and the GitHub REST API, but GitHub rejected both because the active CLI account is not a collaborator authorized to create pull requests. Issue #38 and PR #35 remain untouched. An authorized collaborator must create the draft PR from the pushed branch.

## J. Issue #40 follow-up — navigation and management readiness

The current repository HEAD is based on `ac2571b` (PR #39). The related draft PR #41 is this follow-up; no other open PR was identified as implementing the requested management APIs. Issue #40 has no additional comments.

The Platform sidebar no longer includes the account-scoped “My Tenants” item. An authenticated profile-menu entry named “Tenant workspaces” still opens the existing `/tenants` route. The route and its existing API-backed tenant creation, invitation, and member-management flows are unchanged; they continue to use `/api/v1/tenants/mine` only for the signed-in user's memberships. There is no tenant context-switching contract in the current API, so this change does not invent or persist a selected-tenant context.

Global Tenant Management, User Management, and Platform Administrators remain **BLOCKED**. The current API has no global tenant/user/administrator directory or detail endpoints and no corresponding stored procedures. `/api/v1/tenants/mine` is not a global directory and must not be used as one. Existing role/permission matrix and tenant membership endpoints are not substitutes for platform administrator or global account management.

No new role, permission, grant, route, or mutation was introduced. The permission names and database grant decisions for the requested global directory and lifecycle features are not approved in the available contracts. Administrator assignment/revocation and tenant/user status actions must remain unavailable until their permission model, SQL procedures, audit behavior, and owner/last-administrator/self-escalation safeguards are approved. Do not execute SQL, create a test database, modify Core, or deploy as part of this follow-up.

### Validation and manual UAT

| Check | Result |
|---|---|
| `npm test` | PASS; 15 test files, 109 tests passed. |
| `npm run build` | PASS; TypeScript build and Vite production build succeeded. Rollup emitted two upstream Zod annotation warnings. |
| `dotnet test tests/KLOP.Platform.UnitTests/KLOP.Platform.UnitTests.csproj --configuration Release` | PASS; 263 tests passed, including route contracts. No API source changed. |
| Authenticated live / management UAT | NOT RUN; no approved global management APIs, permission grants, or authorized runtime session are available. |

No positive global-management workflow was exercised; the management features are not ready for operational UAT.

When approved API contracts and an isolated test environment are available:

1. Sign in as a personal user and an organization user; use “Tenant workspaces” and verify `/tenants` shows only each user's memberships, with existing authorized create, invite, and member flows intact.
2. Open `/tenants` directly and verify the legacy route remains functional; confirm neither it nor `tenants/mine` is presented as a global directory.
3. Verify the Platform sidebar has no “My Tenants” entry and the tenant workspace link remains available in the authenticated profile menu at desktop and mobile widths.
4. With approved read permissions, verify global tenant search, filters, pagination, detail, and status are sourced from the Platform API; verify a caller without permission is denied on direct API and UI access.
5. With approved read permissions, verify user directory/detail and membership overview exclude credentials, tokens, and other secrets; verify unauthorized and cross-tenant requests fail closed.
6. Only after explicit mutation approval, verify tenant/user status actions and platform role assignment/revocation produce database audit records and honor owner/last-administrator, self-escalation, concurrency, and cross-tenant safeguards.
7. Record API responses and audit outcomes using non-production test identities only. Do not attempt mutations against Development or Production data.
