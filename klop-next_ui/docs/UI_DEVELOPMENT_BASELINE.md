# KLOP NEXT UI Development Baseline

**Audit scope:** `klop-next_ui/src`, its route/module registry, API services, current UI documentation, Platform API endpoint mappings, and the Core document API boundary. Source code is the implementation authority; API availability below is based on current frontend services and backend source/contracts in this checkout.

## Existing implementation

- React 19, TypeScript strict mode, Vite, React Router, TanStack Query, Axios, React Hook Form, Zod, Radix Dialog, and Tailwind.
- Authentication uses in-memory access tokens and an HttpOnly refresh cookie; profile retrieval, login/logout, registration, and verification use the existing Platform API.
- Platform shell, navigation registry, responsive sidebar, theme switching, shared inputs, buttons, dialogs, loading/error/empty states, and status badges exist.
- Platform registration lists/details/timeline, legal document administration, notifications configuration, system configuration, role-permission matrix, and registration setup use existing API services and permission discovery where provided.
- `My Tenants` is account-scoped and separate from global tenant management. Tenant creation, organization type lookup, invitation initiation, invitation acceptance by known ID, tenant role actions, and member removal use existing services. No tenant member directory is exposed by the API.
- Added in this development: `/workspace` uses the real `tenants/mine` response, and `/tenants/:tenantId/documents` identifies the Core API capability and the missing Platform gateway without sending requests to Core.

## Missing and partial implementation

| Module | Current status | Required work | API dependency | Target phase |
|---|---|---|---|---|
| Platform overview | Partial | Add authorized aggregate tenant/user/activity/system metrics; retain unavailable values until available | Platform aggregate summary and activity contracts | 1 |
| Global tenant management | Blocked | Directory, detail, profile, status changes, activity, and audited confirmations | Approved global tenant read/write contracts and permissions | 1 |
| Global user management | Blocked | Directory, detail, affiliations, status changes, and activity | Approved global user contracts and permissions | 1 |
| Platform administrators | Blocked | Directory/detail, effective permissions, role assignment/revocation, activity | Administrator and platform-role contracts with last-admin protections | 1 |
| Registrations | Partial/available | Existing summary/list/detail/timeline; review/approval and required-document workflow remain unsupported | Review and onboarding document contracts | 1 |
| Platform roles & permissions | Available | Existing permission matrix and audited batch changes; preserve separation of platform and tenant grants | Existing role-permission API | 1 |
| Platform setup | Partial/available | Existing configuration/legal/notification flows; some setup areas remain read-only or unavailable | Existing configuration-specific contracts | 1 |
| Platform monitoring/audit | Blocked | Searchable health, processing, audit, and security views | Authorized safe projections and filters; job contract for processing | 1/5 |
| My Tenants | Available/partial | Preserve account-scoped list; add continued status and workspace navigation | Existing tenant APIs | 2 |
| Tenant member management | Partial | Existing by-ID operations; searchable members, invitations, roles, and history need list APIs | Tenant-scoped directory contracts | 2 |
| Tenant roles/configuration | Partial/blocked | Tenant role directory/matrix, preferences, configuration history | Tenant role and configuration contracts | 2 |
| Document management | UI route added; integration blocked | Directory, groups, PDF upload, versions, exact-version review, configuration UI | Core API has routes; Platform browser gateway and identity forwarding are absent | 3/5 |
| User workspace | Partial | Personal workspace and profile exist; invitation inbox, personal notifications, profile editing, password change, and session listing are absent | User self-service contracts | 4 |
| Shared UI/API | Partial/available | Continue shared state/accessibility coverage and avoid direct page-level requests | Existing Axios and shared UI components | 5 |

## Placeholder and unavailable routes

- `/platform/tenants`: no global tenant directory contract.
- `/platform/administrators`: no administrator directory/role contract.
- `/users`: no global user directory contract.
- `/processing-monitor`, `/system-health`, `/audit-logs`, `/security-logs`: no authorized searchable data contract for the requested views.
- `/tenants/:tenantId/documents`: Core has document APIs, but Platform does not currently expose a browser-facing gateway. The UI explicitly reports this integration boundary and makes no direct Core request.

Unavailable state is feature availability, not authorization. Existing API-backed pages continue to rely on backend authorization; navigation visibility is not a security boundary.

## Existing API integration

- Auth/session and current profile.
- Current-user tenants and supported tenant/membership actions.
- Registration summary/list/detail/timeline.
- Platform legal documents, role-permission matrix, system configuration, notification template administration, and organization/tenant type lookups.
- Shared API client provides correlation IDs, bearer-token attachment, refresh retry, unauthorized notification, response-envelope validation, and normalized errors.

## Architecture and development priorities

1. Keep global tenant/user/administrator features separate from account-scoped tenant and tenant-member features.
2. Do not call Core document endpoints from the browser; add a UI adapter only after Platform publishes and authorizes gateway contracts.
3. Keep unavailable metrics and lists visually unavailable; never populate them with fabricated production-shaped records.
4. Add API-backed actions only after verifying endpoint, authorization, request/response, concurrency, and error contracts.
5. Continue using existing shared UI and API helpers; preserve the current route/module registry and local changes.

## Git scope note

At audit time the repository had existing local modifications outside `klop-next_ui`, including Core API, Platform API, deployment, and UI test files. Those changes were not edited by this frontend task. Existing uncommitted changes to `src/app/modules.ts` and `src/components/AppShell.tsx` were preserved and extended only where required for workspace routing.
