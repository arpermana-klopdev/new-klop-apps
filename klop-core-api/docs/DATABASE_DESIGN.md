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

An additive SQLite v2 invoice-processing schema is documented as a
non-executable proposal in [SQLITE_V2_INVOICE_PROPOSAL.md](SQLITE_V2_INVOICE_PROPOSAL.md).
It is not embedded in Infrastructure or Database Studio, is not migrated or
executed, and does not change the v1 source manifest or historical snapshot.
