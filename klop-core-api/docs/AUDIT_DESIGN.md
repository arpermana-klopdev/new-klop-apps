# Audit design

`aud_AuditEvents` is append-only in SQLite (update/delete triggers) and has a
parameterized insert contract. `IAuditRepository.InsertAsync` requires an
`IUnitOfWorkTransaction`; business mutations and mandatory audit rows can
therefore share the same provider-independent transaction. Integration tests
verify commit and rollback behavior.

Event fields include actor service account, optional verified Platform user and
tenant references, action, entity, sanitized metadata, UTC timestamp,
correlation, and outcome. No business mutations exist yet, so audit writes are
not currently triggered by application workflows. Security events are a
separate append-only table and are recorded for API-key authentication outcomes.
