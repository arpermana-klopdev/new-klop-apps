# KLOP Platform API Endpoint Inventory

**Current source:** MVC route adapters under `src/KLOP.Platform.Api/Controllers/`; `Program.cs` is the composition root. Existing handler implementations remain under `src/KLOP.Platform.Api/Endpoints/`. The route, authorization, and rate-limit contract is maintained in [API_CONTRACT_VERIFICATION.md](api/API_CONTRACT_VERIFICATION.md) and asserted by `ApiRouteContractTests`.

The controller endpoint model exposes 73 routes when platform legal-document administration is enabled, including health/readiness and JWKS. The MVC convention removes the 10 platform legal-document administration routes when that feature is disabled; the registration action also retains the configured Development terms-bypass request contract. The 73-route test inventory is an exact method-and-template comparison against the pre-migration contract.

## Feature map

- Authentication and registration: `src/KLOP.Platform.Api/Controllers/AuthenticationController.cs`
- Tenants and memberships: `src/KLOP.Platform.Api/Controllers/TenantsController.cs`
- Master data and public legal terms: `MasterDataController.cs` and `PublicLegalTermsController.cs`
- Platform legal documents, registrations, role permissions, notifications, and system configuration: their corresponding controllers under `src/KLOP.Platform.Api/Controllers/`
- Health and JWKS: `src/KLOP.Platform.Api/Controllers/SystemController.cs`

Controllers are thin adapters that reuse existing endpoint handlers and Application services; no SQL statements or table DML were added. Procedure dependencies are documented in [DATABASE_DEPENDENCIES.md](DATABASE_DEPENDENCIES.md). The route-contract test checks all 73 route patterns, anonymous/protected metadata, platform permission codes and policies, auth rate limits, registration request selection, upload size/content type, and validation envelopes.

The refresh route continues to require the existing protected cookie and exact configured Origin. Tenant permission checks remain in their existing handlers and stored procedures. Readiness remains method-unconstrained at runtime and is explicitly retained in generated documentation. Multipart upload request documentation is preserved by an OpenAPI operation transformer. Login compatibility remains a separately documented blocker; no real-user login or session flow was exercised.