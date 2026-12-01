# API Contract Verification

## Result summary

- **Mapped route count:** 73 routes including `/api/v1`, health/readiness, and JWKS, when platform legal-document administration is enabled. The pre-migration method/template inventory is asserted in `ApiRouteContractTests`.
- **Route/method verification:** PASS. The test compares every MVC endpoint to the expected method/template key. `/health/ready` intentionally has no HTTP method constraint and retains its all-method behavior.
- **Authentication and authorization:** PASS at endpoint-metadata level. Public health, JWKS, master-data, public legal-terms, registration policy, and anonymous authentication routes remain anonymous; other routes require authorization. The refresh handler retains its cookie/origin checks.
- **Platform permissions:** PASS. The contract test checks permission attributes and dynamic policy requirements for legal documents, registrations, role permissions, notifications, and system configuration. Tenant permission checks remain in their existing handlers.
- **Rate limiting and request contracts:** PASS. The `auth` policy remains on registration policy and authentication routes; the registration action exposes only the configured request DTO. Legal-document upload retains its request-size/content-type metadata and multipart OpenAPI body schema.
- **Validation:** PASS. Focused tests confirm FluentValidation and MVC model-binding failures retain the `VALIDATION_FAILED` envelope and do not echo submitted values.
- **OpenAPI and live behavior:** The full API solution compiles. The upload and health-readiness OpenAPI transformers are registered, but runtime document generation and live HTTP checks were not run because Python is unavailable for the documented isolated SQLite API smoke test and no SQL-backed live API was started.
- **Request/response and data safety:** Existing handlers and DTOs were retained; no SQL, schema, stored procedure, or Studio snapshot changes were made. No live consumer E2E was run.

## Route groups and conditional routes

The 73 exact method/template pairs are maintained in the `ExpectedRoutes` inventory in `ApiRouteContractTests`. It covers:

- Health, readiness, and JWKS.
- Master catalogs and public legal terms.
- Authentication, registration policy, onboarding, and tenant operations.
- Platform legal-document administration, system configuration, registrations, role permissions, and notifications.

Platform legal-document administration is omitted unless its feature flag is enabled, removing its 10 routes. The selected `/api/v1/auth/register` action follows the configured Development terms-bypass setting while retaining the same route.

## Regression evidence

`ApiRouteContractTests` builds the MVC endpoint model without starting the API or connecting to SQL Server. Its focused run passes all six cases, covering all route keys, anonymous/protected metadata, dynamic permission policies, auth-rate-limit metadata, upload limits/content type, registration DTO selection, validation envelopes, and feature-gated routes. The complete unit suite has 175 passing tests and 13 SQLite fixture cleanup failures on Windows because `KlopPlatform.db` remains locked during fixture disposal; the same cleanup issue was present in the pre-change baseline.