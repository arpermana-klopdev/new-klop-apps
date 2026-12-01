# Database design

The independent database is `KlopCoreDB`; Development defaults to SQLite
`App_Data/KlopCoreDB.db`. The offline snapshot is
`database/studio/KlopCoreDB.db`. No connection, credentials, or cross-database
foreign key is shared with KLOP Platform.

SQLite uses prefixed names (`iam_ServiceAccounts`); SQL Server uses schema
names (`iam.ServiceAccounts`). The frozen v1 snapshot contains service-account
type, role, permission, configuration catalogs and append-only audit/security
event records. The Development v2 runtime adds tenant-scoped document groups,
documents/versions, intake batches/items, review decisions, scoped document
configuration, and audit events; it does not seed tenant rows.

Versioned SQLite schema and seed scripts are embedded in Infrastructure for
Development initialization. The deterministic Database Studio builder
continues to build the preserved v1 snapshot. SQLite persistence uses
parameterized Dapper commands. SQL Server repositories call Dapper with
`CommandType.StoredProcedure`. SQL Server schema and procedures are proposals
only; no migration is auto-run in Production.

SQLite stores UTC ISO-8601 text and uses an integer `RowVersion`; the SQL Server
proposal maps times to `datetimeoffset` and optimistic concurrency to
`rowversion`. SQLite write locking differs from SQL Server row-version
concurrency. See the [ERD](DATABASE_ERD.md), [data dictionary](DATA_DICTIONARY.md),
and [procedure mapping](STORED_PROCEDURE_MAPPING.md).

The historical invoice-processing proposal is retained only for traceability
in [SQLITE_V2_INVOICE_PROPOSAL.md](SQLITE_V2_INVOICE_PROPOSAL.md); it is not the
runtime v2 schema. Implemented v2 details are in
[DOCUMENT_MANAGEMENT_V1_1.md](DOCUMENT_MANAGEMENT_V1_1.md). Database Studio
continues to validate the v1 snapshot; neither that snapshot nor its source
manifest is changed.
