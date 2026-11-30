# Architecture

## Implemented

The solution targets `net10.0`, matching the existing Platform API. The new
CORE API uses MVC controllers with `[ApiController]`, attribute routes, and
`app.MapControllers()` only. No Minimal API route mapping is used.

Dependency direction:

```text
Domain       -> (none)
Contracts    -> (none)
Application  -> Domain, Contracts
Infrastructure -> Application
Api          -> Application, Contracts, Infrastructure
Worker       -> Application
```

Database connections, providers, Dapper repositories, and provider-specific
SQL remain in Infrastructure. Application uses provider-independent interfaces.
The Worker is a console foundation only and starts no scheduler, consumer, or
background service.

The current Platform API uses a different endpoint mapping style; CORE follows
this specification's explicit controller requirement instead. No project
reference to `klop-next-platform-api` exists.

Controller composition is `AddControllers()` plus `MapControllers()` with
attribute-routed controllers. The architecture validator rejects Minimal API
route methods, `MapPath`, missing controller registration, and controllers
without `[ApiController]` and `[Route]`.

The Development operational-log buffer is an explicitly registered logging
hosted service, not a business worker. It is not registered outside Development
or when `KlopCore:Logging:DatabaseEnabled` is false.

## Proposed boundaries only

Integration Layer, Channel Adapters, Document Repository, Orchestration,
Queue/Event Processing, Workflow Engine, Retry/DLQ, Scheduling, OCR, AI
Extraction, Document Intelligence, Canonical Mapping, Rule Validation, Output
Generation, CEISA, and Operations Monitoring are future boundaries. No
business-processing implementation or external connection is included.

## HOLD / unverified

SQL Server procedure contracts are prepared but not executed. No Production
connectivity, database provisioning, or deployment behavior has been verified.
Future Platform integration requires a trusted platform-session-derived actor
and tenant context, separate secret keys for APPLICATION and ADMIN roles,
approved secret storage, HTTPS, and private network restrictions. CORE does not
currently accept tenant context from a client or make Platform API calls.
