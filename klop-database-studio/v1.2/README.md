# Database Studio v1.2 — offline configuration projection

**WORKING / SQL HOLD / NOT LIVE / NOT FROZEN; SQL Server model UNVERIFIED.**
Source checkpoint `653d8ce8c89d212e74d52af5b359a16c46632bef`. This is an offline design projection, not a runtime database, deployment, authorization decision, or evidence of live readiness. Preserve all prior versions.

The v1.1 60-domain-table snapshot gains four `cfg__` tables (64 domain + 3 Studio); eight exact PLATFORM configuration permission definitions and metadata rows increase both totals to 45. All eight and the ten notification permissions are HOLD, non-effective, non-editable and unassigned; actual role mappings remain empty. Sixteen informational account policies remain unchanged. The inherited 22 configuration rows are unchanged: 20 null/disabled placeholders and two false notification gates. The inherited `database.command_timeout_seconds` placeholder is null/disabled (its legacy IsEditable field is 1); the new policy is HOLD and IsManageable=0. No new target or value is inserted. All 12 safe policies are locked; only this candidate is proposed for INTEGER 1–120. No users, tenants, business/audit records, operational credentials or new request/decision/history records are saved. Prior hypothetical grants remain separate in `seed_projection.json` and are not grants.

## Rebuild and validate

Python 3 standard library only. From the repository root:

```sh
python -B klop-database-studio/studio.py --db klop-database-studio/v1.2/KlopPlatform.db inspect
python -B klop-database-studio/studio.py --db klop-database-studio/v1.2/KlopPlatform.db validate
python -B klop-database-studio/v1.2/validate.py
python -B klop-database-studio/v1.2/test_rebuild.py
```

`build.py --base <v1.1-directory> --output <new-directory>/KlopPlatform.db` verifies the pinned v1.1 manifest and each of its files, DB hash and metadata version before copying. It refuses to overwrite the DB or either generated JSON sidecar. The output directory must already exist. The builder reads `configuration_schema.sql` beside itself. The validator uses the pinned v1.1 validator in memory, changing only the expected table and permission counts, then runs additional v1.2 checks on a read-only DB copied to memory. Fixtures are rolled back; report output is restricted to v1.2 and cannot overwrite inputs or a database. `test_rebuild.py` creates and removes a dedicated scratch directory within v1.2, compares every `sqlite_master` object and every table's data, and runs validation on the independently rebuilt database. It excludes only the random rowversion bytes of newly seeded v1.2 policy, permission, and metadata rows; inherited data is compared exactly. Independent snapshots may differ in bytes because these placeholder blobs are random. The committed snapshot's hash identifies its exact bytes.

## Mapping and boundaries

The SQL Server policy deliberately has **no FK to the target configuration**. The target row already exists as an inherited placeholder; unchanged does not mean usable. SQLite request checks additionally restrict the key and numeric range to the one candidate. These are **stronger local approximations** of procedure filters, not SQL Server table constraints. SQLite affinity, text/GUID representation, widths, date/time semantics and binary collation do not reproduce SQL Server. Random 8-byte BLOB rowversions do not advance automatically and are not concurrency tokens. Lifecycle triggers use NULL-safe `IS NOT`, prevent replacement via extra insert guards even with recursive triggers off, and approximate source update/delete protections; they are not stored procedures. The request table also uses SQLite `WITHOUT ROWID` so a replacement cannot bypass its request-ID guard via an implicit rowid; this is a local storage approximation, not a SQL Server table option.

Seven canonical APIs (catalog, requests, history, create, edit, transition, apply) are not implemented or executed here. Their session/role authorization, ownership and permission checks, policy/target rowversion checks, target existence and eligibility, stale recovery, cross-table decision/history consistency in list procedures, real SQL Server locks, atomic audit, and server grant behavior remain **UNVERIFIED**. The local cancellation fixture only simulates preserving approval evidence; it does not prove the procedure path. No production SMTP, SQL Server, live UAT, deployments, grants, role-mapping/readiness activation or FROZEN changes are authorized by this snapshot.
