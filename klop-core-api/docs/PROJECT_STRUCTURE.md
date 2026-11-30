# Project structure

```text
KLOP.Core.sln
src/
  KLOP.Core.Api/             Controllers, auth, policies, middleware, composition
  KLOP.Core.Application/     Provider-independent use cases and ports
  KLOP.Core.Domain/          Foundation domain records
  KLOP.Core.Infrastructure/  Dapper, SQLite/SQL Server providers and repositories
  KLOP.Core.Contracts/       HTTP response contracts
  KLOP.Core.Worker/          Inactive console foundation; no background loop
database/
  sqlite/schema/              Versioned schema SQL
  sqlite/seeds/               Synthetic foundation metadata only
  sqlite/queries/             Named, parameterized SQLite SQL
  sqlserver/stored-procedures/Proposal-only procedure contract
  studio/                     Builder, snapshot, checksums, ERD/data dictionary
  security/                   Reserved for database security artifacts
  validation/                 Reserved for validation artifacts
tests/
  KLOP.Core.UnitTests/
  KLOP.Core.IntegrationTests/
scripts/                       PowerShell entry points and .NET database tool
docs/                          Architecture, API, security, database, validation
```

The runtime Development database is `src/KLOP.Core.Api/App_Data/KlopCoreDB.db`;
it is ignored by Git. `database/studio/KlopCoreDB.db` is a sanitized, synthetic,
reproducible design snapshot and is not the runtime database.
