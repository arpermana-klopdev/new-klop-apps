# Platform API Controller Refactor Report

## Summary

Replaced Minimal API route mappings with 11 thin MVC controllers while retaining the existing endpoint handlers and their business/data-access behavior. The API now registers MVC controllers and maps controller endpoints. No database or frontend application behavior was intentionally changed.

## Route and security contract

- The contract test compares all 73 expected method/template pairs, including health, readiness, and JWKS, against the MVC endpoint model.
- Anonymous/protected endpoint metadata is asserted for every route. Platform permission attributes and their dynamic authorization policies are checked for legal documents, registrations, role permissions, notifications, and system configuration. Tenant permission checks remain in the existing handlers.
- The `auth` rate-limit policy remains on registration policy and authentication routes. Login and registration response metadata is retained.
- Readiness remains method-unconstrained at runtime; its OpenAPI document transformer continues to publish the readiness GET operation.
- Platform legal-document administration remains feature-gated and removes its 10 routes when disabled. Registration uses only the request DTO selected by the configured Development terms-bypass setting.
- Multipart upload metadata, the 52,690,432-byte request limit, and the OpenAPI multipart request body are preserved.
- FluentValidation and MVC model-binding failures retain the `VALIDATION_FAILED` envelope. Model-binding responses do not echo submitted values.

The test inventory and contract details are in [API_CONTRACT_VERIFICATION.md](docs/api/API_CONTRACT_VERIFICATION.md); feature locations are in [ENDPOINT_INVENTORY.md](docs/ENDPOINT_INVENTORY.md).

## Data and scope safeguards

- Existing endpoint handlers, DTOs, stored-procedure calls, and response behavior were reused; no SQL, schema, procedure, or application data changes were made.
- The frozen Studio v1.2 database SHA-256 matched its committed `SHA256SUMS.txt` entry. No Studio or SQLite runtime database was edited.
- `klop-core-api`, frontend business logic, and the static OpenAPI contract file were not changed. Frontend API type generation produced no schema diff.
- The registered MVC controllers use the existing authentication/authorization handlers and policies; no permissions were relaxed.

## Validation

| Check | Result |
|---|---|
| `dotnet restore klop-next-platform-api\KLOP.Platform.sln` | PASS |
| `dotnet build klop-next-platform-api\KLOP.Platform.sln --configuration Release --no-restore` | PASS, 0 warnings and 0 errors |
| Focused `ApiRouteContractTests` | PASS, 6/6 |
| Full backend unit tests, serial | 175 passed, 13 failed during Windows SQLite fixture cleanup because `KlopPlatform.db` was locked at disposal. The same cleanup failure occurred in the pre-change baseline. |
| Frontend `npm test` | PASS, 107 tests |
| Frontend `npm run typecheck` | PASS |
| Frontend `npm run api:types` | PASS; generated schema remained unchanged |
| Frontend `npm run build` | PASS; Rollup emitted two existing third-party annotation warnings from Zod |
| SQLite API HTTP smoke test | NOT RUN; the documented Python runner is unavailable in this environment |
| Studio validation scripts | NOT RUN; Python is unavailable in this environment |
| Runtime OpenAPI document fetch / live SQL checks | NOT RUN; no SQL-backed API was started |

## Rollback

Revert the controller-refactor commit/PR to restore the previous Minimal API route mappings. No database migration or Studio/runtime database rollback is needed.
