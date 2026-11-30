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

## Proposed boundaries only

Integration Layer, Channel Adapters, Document Repository, Orchestration,
Queue/Event Processing, Workflow Engine, Retry/DLQ, Scheduling, OCR, AI
Extraction, Document Intelligence, Canonical Mapping, Rule Validation, Output
Generation, CEISA, and Operations Monitoring are future boundaries. No
business-processing implementation or external connection is included.

## HOLD / unverified

SQL Server procedure contracts are prepared but not executed. No Production
connectivity, database provisioning, or deployment behavior has been verified.
