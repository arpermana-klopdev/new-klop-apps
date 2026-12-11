# KLOP NEXT UI API Integration Matrix

Statuses describe evidence in the checked-in frontend service layer and current backend source/contracts. A Core API route is not considered browser-available unless a Platform gateway contract exists.

| Module | UI status | API endpoint | API status | Missing contract | Notes |
|---|---|---|---|---|---|
| Authentication/session | UI READY | `POST /api/v1/auth/login`, `POST /api/v1/auth/refresh`, `GET /api/v1/auth/me`, `POST /api/v1/auth/logout` | API AVAILABLE | None for current session/profile behavior | Tokens remain in memory; refresh credential is HttpOnly. |
| Public registration/verification | UI READY | `GET /api/v1/auth/registration-policy`, `POST /api/v1/auth/register`, `/resend-verification`, `/verify-email` | API AVAILABLE | Persistent PERSONAL/ORGANIZATION onboarding intent and consent contract where required | Do not infer tenant creation from account registration. |
| Platform overview | UI PARTIAL | `GET /api/v1/platform/registrations/summary` | API AVAILABLE for registration counts only | Tenant/user aggregates, platform activity, health projection | Other metrics remain unavailable, not zero. |
| Global tenant management | UI PARTIAL | None | API REQUIRED | Authorized global list/detail, profile/status transitions, activity, member summary | `GET /tenants/mine` is account-scoped and must not be reused. |
| Global user management | UI PARTIAL | None | API REQUIRED | Global search/detail, affiliations, safe account status and activity | Current `auth/me` is self-profile only. |
| Platform administrators | UI PARTIAL | None | API REQUIRED | Directory, effective permissions, role assignment/revocation, audit, safeguards | Role schemas in storage do not prove approved APIs. |
| Registration management | UI READY / PARTIAL | `GET /api/v1/platform/registrations/permissions`, `/summary`, `/`, `/{registrationApplicationId}`, `/{registrationApplicationId}/timeline` | API AVAILABLE | Review/approve/reject and registration-document workflow, if required | Existing list/detail/timeline use backend authorization. |
| Role & permission matrix | UI READY | `GET /api/v1/platform/role-permissions/access`, `/matrix`, `/history`; `POST .../changes/validate`, `POST .../changes` | API AVAILABLE | None for the existing matrix; broader role CRUD is not implied | Keep platform/tenant scopes distinct. |
| Platform system configuration | UI READY | `/api/v1/platform/configurations/...` | API AVAILABLE | None for the supported catalog/request/approval/history workflow | Service layer and permission discovery exist. |
| Platform notifications setup | UI READY | `/api/v1/platform/notifications/...` | API AVAILABLE | Personal notification inbox/preferences/delivery state | Template administration is not a user inbox. |
| Platform legal documents | UI READY | `/api/v1/platform/legal-documents/...` | API AVAILABLE | None for supported document administration | Existing legal document routes are separate from tenant documents. |
| Master data | UI PARTIAL | `GET /api/v1/master/organization-types`, `/tenant-types` | API AVAILABLE for these catalogs | Generic master data read/write contract | Do not invent other catalogs. |
| My Tenants | UI READY | `GET /api/v1/tenants/mine`; `POST /api/v1/tenants` | API AVAILABLE | Tenant directory metadata beyond returned summary | Account-scoped; not global administration. |
| Tenant member actions | UI PARTIAL | Tenant permissions, invitations, invitation accept, membership remove, role assign/revoke endpoints | API AVAILABLE for known IDs/actions | Member/invitation/role directory and discovery APIs | Server remains authoritative for permission checks. |
| Tenant documents | UI PARTIAL / INTEGRATION BLOCKED | Core: `GET /api/v1/documents`, `/document-groups`, document version/review routes, and `POST /api/v1/documents/uploads` | Core API AVAILABLE; Platform gateway API REQUIRED | Browser-facing Platform proxy, permission contract, identity forwarding, response mapping | UI intentionally does not send requests directly to Core. |
| Document processing/OCR/AI | UI PARTIAL | None | API REQUIRED / future capability | Job creation/status and any processing result contracts | Current Core document lifecycle does not create jobs or provide OCR/AI. |
| Tenant roles/configuration | UI PARTIAL | Tenant permission read exists; Core scoped document configuration is separate | API REQUIRED for role catalog/config UI | Tenant role catalog, tenant permission matrix, broader config routes/history | Existing known-ID role actions do not constitute a role directory. |
| User workspace | UI PARTIAL | `GET /api/v1/tenants/mine`, `GET /api/v1/auth/me` | API AVAILABLE for tenant summary/profile | Personal invitations, notifications, profile update, password change, session listing | New workspace uses only returned account data. |
| Audit/security logs | UI PARTIAL | Module-specific histories exist for some features | API REQUIRED for unified search | Authorized cross-module audit/security search and safe projection | Do not expose private payloads or infer event records. |
| System health | UI PARTIAL | Platform readiness route exists | API REQUIRED for an authorized dependency breakdown | Safe authenticated health summary and service-level fields | Readiness status is not a detailed monitoring feed. |
| Processing monitor | UI PARTIAL | None | API REQUIRED | Authorized job/batch list/detail and supported status/action contract | No job-processing data is fabricated. |

`API AVAILABLE` means a matching source-backed operation exists, not that deployment, permissions, CORS, or runtime readiness has been validated.
