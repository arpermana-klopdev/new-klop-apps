# Database design

The independent database is `KlopCoreDB`; Development defaults to SQLite
`App_Data/KlopCoreDB.db`. The offline snapshot is
`database/studio/KlopCoreDB.db`. No connection, credentials, or cross-database
foreign key is shared with KLOP Platform.

SQLite uses prefixed names (`iam_ServiceAccounts`); SQL Server uses schema
names (`iam.ServiceAccounts`). Candidate tables were normalized into
service-account type, role, permission, and configuration catalogs plus
append-only audit/security event records. No placeholder business tables or
tenant rows are seeded.

SQLite schema and seed scripts are embedded in Infrastructure for Development
initialization and are independently run by the deterministic Database Studio
builder. SQLite queries are named `.sql` files and Dapper parameters. SQL Server
repositories call Dapper with `CommandType.StoredProcedure`. SQL Server schema
and procedures are proposals only; no migration is auto-run in Production.

SQLite stores UTC ISO-8601 text and uses an integer `RowVersion`; the SQL Server
proposal maps times to `datetimeoffset` and optimistic concurrency to
`rowversion`. SQLite write locking differs from SQL Server row-version
concurrency. See the [ERD](DATABASE_ERD.md), [data dictionary](DATA_DICTIONARY.md),
and [procedure mapping](STORED_PROCEDURE_MAPPING.md).
