# KLOP CORE document management v1.1

**Status: implementation package for owner review.** This package implements
document organization, private intake, immutable versions, review, and scoped
setup configuration. It does not implement processing jobs, Run, OCR/AI,
canonical invoices, Excel output, or a worker. Upload, review, and version
creation never create processing jobs.

Scope crosswalk: frozen Core roadmap `KLOP-MVP-3ROADMAPS-FROZEN-20261201`
(CORE-01/S02/S03/S06/S07 and CORE-02/S10), with document/review
prerequisites for CORE-03. Dependencies are Platform P03/D01 and UI U02.
The Platform remains the only browser-facing gateway; no Platform or UI
integration is included. The target local MVP date remains a target, not a
PASS. SQL Server remains HOLD.

## Trust and access

Every document route requires an existing service API key with a
database-backed permission and `X-Klop-Platform-Identity`, a signed Platform
assertion verified by Core. Core verifies RS256 signature, configured issuer
and audience, expiry/not-before, and assertion service-account ID against the
authenticated API-key account. Verified actor/scope/tenant claims are added
only after validation. Request bodies, route values, query parameters, and
other headers never establish tenant identity.

Configure the verifier through deployment/bootstrap settings
`KlopCore:PlatformIdentity:Issuer`, `Audience`, and `PublicKeyPem`. Do not
commit private signing keys, real assertions, or production secrets. A missing
or invalid verified identity fails closed. Service-key permission denial is
403; missing/invalid identity is 401; platform-only identities cannot read or
mutate tenant documents. Cross-tenant document/group reads are indistinguishable
from missing resources (404). All database queries and foreign keys include
the verified tenant reference where ownership applies.

The API persists success/failure audit events for authenticated document
requests and transactional audit rows for business mutations. Event records
contain safe action/status codes and opaque actor/service references only;
request bodies, document bytes, filenames, and private storage references are
not written to operational logs.

## Implemented lifecycle boundaries

```text
UPLOAD BATCH: PROCESSING -> COMPLETED | PARTIAL | FAILED
DOCUMENT:     stable DocumentId; mutable current-version pointer
VERSION:      immutable original -> PENDING_REVIEW -> APPROVED | REJECTED
GROUP:        tenant-owned group <-> tenant-owned documents
CONFIG:       DRAFT -> PUBLISHED (published versions immutable)
```

The document review state is not a processing-job state. New versions use a
new immutable `DocumentVersionId`, increment the per-document version number,
point to the same-document predecessor, and start `PENDING_REVIEW`. Existing
originals and review decisions remain retrievable. An approval never transfers
to a later version. Filename or hash matches do not create revisions; matching
tenant content is reported as a duplicate outcome.

There is no Run route, job/outbox table, background dispatch, OCR, AI, invoice
canonicalization, or output generation. A future manual Run must explicitly
target an approved exact `DocumentVersionId`, authorize, pin the effective
configuration versions, apply idempotency, and commit its job/transition/audit/
outbox before returning 202. The separate
[future Run OpenAPI](openapi/document-jobs-v1.yaml) is a design contract only.

## Physical SQLite v2 design

SQLite v2 is a versioned additive migration over the existing 18 v1 tables.
The application still uses opaque `TEXT` tenant references and named/parameterized
SQL through Dapper; the v1 tables and their permission/authentication/logging
behavior remain unchanged. V2 adds these ten tables:

| Table | Columns/data contract and enforced invariants |
|---|---|
| `mst_DocumentTypes` | `DocumentTypeCode` PK, unique `DisplayName`, `IsActive` boolean check, positive `RowVersion`. The ten seeded codes are the fixed supported catalog; platform-scoped `MASTER_DATA/document-types` is the only way to change labels/active flags. |
| `doc_DocumentGroups` | Opaque group PK, `TenantReference`, bounded `GroupName`, optional bounded description, actor/timestamps, optimistic `RowVersion`; unique tenant/group ID and tenant/group name. |
| `doc_Documents` | Stable `DocumentId` PK; tenant, type, current SHA-256, PDF media type, byte length, current version number, creator/time. Hash is lowercase 64-hex and unique within tenant. Composite deferred FK ensures current version belongs to the same tenant and document. |
| `doc_DocumentVersions` | Opaque version PK; tenant/document, unique positive version number, optional same-document predecessor, unique tenant SHA-256, optional idempotency/fingerprint, PDF metadata, sanitized filename, unique private object reference, review status, actor/time. Composite FKs prevent cross-tenant/cross-document predecessors. |
| `doc_DocumentGroupMembers` | Composite PK `(TenantReference, DocumentGroupId, DocumentId)`, adding actor/time, and composite tenant/group/document FKs. A document can be in multiple groups; group membership does not create a processing batch. |
| `doc_DocumentUploadBatches` | Opaque intake batch ID, tenant/actor, bounded idempotency key and SHA-256 request fingerprint, optional tenant group, checked batch status, created/completed time. Unique `(TenantReference, ActorReference, IdempotencyKey)`. |
| `doc_DocumentUploadBatchItems` | Batch-local item number, type, sanitized name, hash/length/media, private storage reference, resulting document/version/current version, checked per-item status and bounded safe result code. Tenant/batch and resulting entity FKs; pending rows keep result IDs null until metadata commits. |
| `doc_VersionReviewDecisions` | Append-only decision ID, tenant/document/exact version, `APPROVE`/`REJECT`, actor, bounded reason, policy-version ID, UTC time. Composite FKs and update/delete rejection triggers preserve immutable history. |
| `cfg_DocumentManagementConfigVersions` | Opaque version ID; `PLATFORM`/`TENANT` scope with scope-specific nullable tenant, fixed config type/key, positive version, checked draft/published state, validated JSON, creator/editor/publisher references and timestamps. Partial unique indexes handle platform and tenant version scopes; published versions cannot be updated. |
| `doc_DocumentAuditEvents` | Opaque event ID, scope/tenant, authenticated service-account FK, actor, action/entity/outcome, bounded safe JSON, correlation ID and UTC time. Update/delete triggers preserve append-only audit. |

The additive migration also creates tenant/type/time document lookup,
tenant/document/version lookup, group-membership, upload-batch, review-history,
configuration-scope, and audit query indexes. The platform seed supplies the
ten fixed document types, document permissions/role grants, and published
default upload/review/master-data configurations. `INSERT OR IGNORE` seeds
are rerun safely during initialization.

### Logical ERD

```mermaid
erDiagram
    mst_DocumentTypes ||--o{ doc_Documents : types
    doc_Documents ||--|{ doc_DocumentVersions : versions
    doc_DocumentGroups ||--o{ doc_DocumentGroupMembers : groups
    doc_Documents ||--o{ doc_DocumentGroupMembers : organized_as
    doc_DocumentUploadBatches ||--|{ doc_DocumentUploadBatchItems : intake_items
    doc_Documents ||--o{ doc_DocumentUploadBatchItems : results_in
    doc_DocumentVersions ||--o{ doc_DocumentUploadBatchItems : results_in
    doc_Documents ||--o{ doc_VersionReviewDecisions : review_history
    doc_DocumentVersions ||--o{ doc_VersionReviewDecisions : reviewed_exactly
    cfg_DocumentManagementConfigVersions ||--o{ doc_VersionReviewDecisions : policy_snapshot
```

Tenant-bearing composite keys/FKs are the data boundary; a matching ID alone
cannot join or mutate another tenant's record. Audit `EntityIdentifier` is
opaque and not a storage capability.

## Migration, backup and rollback

`database/sqlite/schema/002_document_management.sql` is embedded as migration
002 and applied transactionally by the initializer. On fresh Development DBs,
001 then 002 are applied; v1 DBs advance to v2; a database with a future
`user_version` fails closed. Versioned seed scripts are rerun in the same
transaction. Migration tests use isolated temporary SQLite files and cover
fresh initialization, v1-to-v2 upgrade, repeated seeding, and concurrent
initialization.

Before any authorized local use of a non-ephemeral database, stop Core and
make a consistent SQLite backup using SQLite's backup API or a quiesced file
copy with WAL checkpointing. Verify the backup with `PRAGMA integrity_check`
and retain it outside the repository. Do not initialize the committed Studio
snapshot or use it as runtime/test storage.

There is no destructive down migration. To roll back the application to a
v1-only build, stop Core and restore the pre-migration v1 backup as a complete
database; the v1 initializer correctly rejects a v2 `user_version`. Do not
hand-delete v2 tables or downgrade `PRAGMA user_version`, because they may
contain data and create an inconsistent schema. SQL Server DDL and execution
remain HOLD.

## Local UAT guide

Use the 11 supplied sample PDFs only for authorized, manual, local UAT. Do not
copy them into fixtures, issue comments, logs, cloud services, or test data;
do not record their filenames, contents, identifiers, payment references, or
extracted values. Automated tests use generated synthetic PDF-like fixtures
and isolated temporary databases/storage only. No target XLSX is needed for
this package.

Prerequisites:

1. Use a controlled Development environment and the setup in `README.md`.
   Core's Development local object root is `App_Data/PrivateDocuments`; it is
   private application storage and not a public static-file directory.
2. Provision a local service API key for an account with the required
   database-backed permission.
3. Configure the Platform assertion issuer, audience, and public key through
   local environment/user-secret bootstrap. Obtain a valid short-lived signed
   assertion from the authorized Platform/test signer bound to the exact API
   service-account ID. Never use a fabricated tenant header or store a private
   signing key in this repository.
4. Send both `X-API-Key` and `X-Klop-Platform-Identity` from a private local
   client. Core is not a browser endpoint; UI traffic must go through Platform.

Suggested checks and expected outcomes:

| Check | Expected result |
|---|---|
| Missing API key, missing/invalid assertion, expired assertion, wrong audience, or service-account mismatch | 401; bounded Problem Details; no tenant data returned |
| Valid assertion without route permission | 403; deny-by-default permission behavior |
| Create a group and add a document to it | Tenant-owned group, incrementing row version, idempotent membership |
| Upload multiple PDFs with one or per-file `documentTypeCodes` value and `Idempotency-Key` | One batch response, one safe outcome per item; no Run/job side effect |
| Upload same key and same request again | Same durable batch/result; `isReplay: true` |
| Reuse key with changed request | 409; no second batch |
| Mix valid PDF with wrong media type, extension, size, or `%PDF-` signature | Valid item is stored; invalid item has a safe failure code; batch is partial/failed |
| Upload same content in the same tenant | `DUPLICATE`, not a new document or revision |
| Upload same synthetic content under a different tenant | Independent tenant-owned document; no cross-tenant duplicate disclosure |
| Read/download a document from another tenant | 404; no object key/path returned |
| Create a version with current expected version | Next immutable version is `PENDING_REVIEW`; prior original remains readable |
| Submit a stale expected version or duplicate idempotency key with changed body | 409; current pointer unchanged |
| Approve/reject an exact version | Decision, actor/time/reason/policy reference persisted only against that version |
| Create a later version after approval | New version is `PENDING_REVIEW`; no inherited decision |
| Draft, validate, publish and read scoped policies/config history | Supported schema only; published version immutable; tenant override wins only for allowed policy types |
| Inspect local table catalog after upload, version and review | No job or outbox table/row; no worker dispatch |
| Inspect operational logs and API responses | No document bytes, private references, raw assertions/API keys, or sample identifying values |

Manual UAT is not performed by automated CI and remains an owner-controlled
acceptance gate. Do not mark the package PASS from local tests alone.

## Tests and evidence

Primary local commands:

```sh
dotnet build klop-core-api/KLOP.Core.sln --configuration Release
dotnet test klop-core-api/KLOP.Core.sln --configuration Release
pwsh -NoLogo -NoProfile -File klop-core-api/scripts/validate-architecture.ps1
```

Additional automated integration tests verify schema migration/foreign keys,
upload idempotency and duplicates, cross-tenant query boundaries, group
optimistic concurrency, version and review isolation, scoped configuration
publishing, and the absence of job/outbox tables. Unit tests exercise malformed
signed assertions, local path validation and content hashes, and the S3
adapter through an in-memory client seam; no live S3 call is made.

The committed Studio SQLite v1 snapshot is preserved byte-for-byte; verify its
SHA-256 against the existing validation evidence before final review. GitHub
Actions status and local test outcomes are reported separately in the PR.
