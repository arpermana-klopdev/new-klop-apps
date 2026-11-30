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
