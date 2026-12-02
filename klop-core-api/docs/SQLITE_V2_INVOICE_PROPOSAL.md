# Historical invoice-processing schema proposal

> **Superseded by owner-approved v1.1.** This historical v1.0 document
> proposed a broad invoice-job schema only. It is not the implemented SQLite
> v2 schema and must not be used as a migration or runtime table catalog.
> The additive document-management migration is
> `database/sqlite/schema/002_document_management.sql`; its exact tables,
> relationships and migration/rollback rules are documented in
> [DOCUMENT_MANAGEMENT_V1_1.md](DOCUMENT_MANAGEMENT_V1_1.md). No job,
> outbox, OCR, AI, canonical invoice, mapping-profile, or output tables were
> added. No Run endpoint or worker exists.

**Historical proposal only. Not an executable migration or runtime schema.**

This was an additive design for a proposed synthetic invoice job contract.
Do not apply it to Development or Production.
The `database/sqlite` scripts, source mapping, version manifests, and
`database/studio/KlopCoreDB.db` v1 snapshot remain untouched and byte-for-byte
preserved. Any later implementation requires a separately reviewed migration,
backup/restore plan, and tests.

## Proposed entity relationship

```mermaid
erDiagram
    doc_Documents ||--o{ doc_DocumentJobs : processed_by
    doc_DocumentJobs ||--o{ doc_OutboxMessages : emits
    doc_DocumentJobs ||--o{ doc_JobTransitions : records
    doc_DocumentJobs ||--o{ doc_OcrPageEvidence : captures
    doc_DocumentJobs ||--o{ doc_AiOutputs : extracts
    doc_DocumentJobs ||--o| inv_Invoices : canonicalizes
    inv_Invoices ||--|{ inv_InvoiceItems : contains
    doc_OcrPageEvidence ||--o{ inv_InvoiceFieldLineage : sources
    doc_AiOutputs ||--o{ inv_InvoiceFieldLineage : sources
    doc_MappingProfiles ||--o{ doc_DocumentJobs : selects
    doc_MappingProfiles ||--o{ doc_OutputFiles : renders
    doc_DocumentJobs ||--o| doc_OutputFiles : produces
    doc_DocumentJobs ||--o{ aud_AuditEvents : audits
    inv_InvoiceItems ||--o{ inv_InvoiceFieldLineage : sources
```

All tenant-owned records carry the tenant ID derived from verified Platform
identity. Composite foreign keys include tenant ID so cross-tenant links cannot
be formed accidentally. Tenant IDs and actor IDs are data from verified claims,
never request-body authority. IDs are opaque text; object references are
private-storage identifiers, not filesystem paths or public URLs.

## Proposed tables and invariants

| Table | Proposed purpose and important fields |
|---|---|
| `doc_Documents` | Private document metadata: `DocumentId` PK, `TenantId`, `Sha256` (64 lowercase hex characters), media type, byte length, opaque private `StorageObjectRef`, created time. Index tenant + hash for duplicate detection; do not make a content hash an authorization credential. |
| `doc_DocumentJobs` | Job state and lease: `JobId` PK, `TenantId`, `DocumentId`, verified `ActorId`, fixed `DocumentType=INVOICE`, profile/version, `State`, attempt/max attempts, available time, lease token/expiry, safe error code, request fingerprint, idempotency key, timestamps. Unique `(TenantId, ActorId, Operation, IdempotencyKey)` and composite unique `(TenantId, JobId)`. |
| `doc_OutboxMessages` | Durable publication intent: message ID, tenant/job, event type, bounded JSON payload, creation/availability, delivery attempts, delivered timestamp. Insert in the same transaction as the job/state change; delivery may repeat. |
| `doc_JobTransitions` | Append-only transition history: tenant/job, from/to state, actor kind/opaque ID, attempt, reason code, correlation ID, UTC time. State updates and transition rows commit together. |
| `doc_OcrPageEvidence` | Page-level OCR evidence: tenant/job, page index, source/provider/version, text or structured evidence, confidence and page dimensions. Apply retention and access controls to potentially sensitive text. |
| `doc_AiOutputs` | Versioned AI result: tenant/job, provider/model, prompt/template version, JSON schema version, validated output JSON, output SHA-256, created time. Never overwrite an earlier extraction version. |
| `inv_Invoices` | Canonical invoice header linked one-to-one to tenant/job: invoice number, supplier identifiers, issue/due dates, currency, totals, validation state, canonical schema version. |
| `inv_InvoiceItems` | Canonical invoice lines: tenant/invoice, line number, description, quantity, unit, unit price, tax, line total, currency. Unique `(TenantId, InvoiceId, LineNumber)`. |
| `inv_InvoiceFieldLineage` | Field-level source: tenant/invoice or item, canonical field/path, OCR evidence ID or AI output ID, JSON pointer, page and optional bounding box, confidence, transformation/version. At least one source reference is required. |
| `doc_MappingProfiles` | Database-driven mapping profile: profile ID/key and version, invoice schema version, one immutable template ID/version, private template reference and SHA-256, mapping JSON, active flag. A profile version maps to exactly one reviewed XLSX template. |
| `doc_OutputFiles` | Private generated workbook: tenant/job, output ID, opaque storage reference, SHA-256, media type, safe download filename, mapping profile/version, creation time. Unique output/job version; access always goes through an authorized Core operation. |
| `aud_AuditEvents` | Existing v1 append-only audit log; v2 job creation, transition, retry, output, and authorization-relevant mutations reference the job as entity and commit with required business mutation/outbox rows. Do not weaken existing append-only behavior. |

## Illustrative additive DDL

The following is a design sketch, not a migration script. Length/check
expressions, foreign-key names, and timestamp conventions must be reconciled
with the eventual migration runner and reviewed before implementation.

```sql
CREATE TABLE doc_Documents (
    DocumentId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    Sha256 TEXT NOT NULL CHECK (
        length(Sha256) = 64 AND Sha256 NOT GLOB '*[^0-9a-f]*'
    ),
    MediaType TEXT NOT NULL,
    ByteLength INTEGER NOT NULL CHECK (ByteLength >= 0),
    StorageObjectRef TEXT NOT NULL,
    CreatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantId, DocumentId)
);

CREATE INDEX IX_doc_Documents_Tenant_Sha256
    ON doc_Documents (TenantId, Sha256);

CREATE TABLE doc_MappingProfiles (
    ProfileId TEXT NOT NULL,
    Version INTEGER NOT NULL CHECK (Version > 0),
    InvoiceSchemaVersion TEXT NOT NULL,
    TemplateId TEXT NOT NULL,
    TemplateVersion TEXT NOT NULL,
    TemplateStorageRef TEXT NOT NULL,
    TemplateSha256 TEXT NOT NULL CHECK (
        length(TemplateSha256) = 64 AND TemplateSha256 NOT GLOB '*[^0-9a-f]*'
    ),
    MappingJson TEXT NOT NULL CHECK (json_valid(MappingJson)),
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1)),
    CreatedAtUtc TEXT NOT NULL,
    PRIMARY KEY (ProfileId, Version)
);

CREATE TABLE doc_DocumentJobs (
    JobId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    DocumentId TEXT NOT NULL,
    ActorId TEXT NOT NULL,
    Operation TEXT NOT NULL CHECK (Operation = 'document-job.create'),
    IdempotencyKey TEXT NOT NULL,
    RequestFingerprint TEXT NOT NULL CHECK (
        length(RequestFingerprint) = 64
        AND RequestFingerprint NOT GLOB '*[^0-9a-f]*'
    ),
    DocumentType TEXT NOT NULL CHECK (DocumentType = 'INVOICE'),
    ProfileId TEXT NOT NULL,
    ProfileVersion INTEGER NOT NULL,
    State TEXT NOT NULL CHECK (State IN (
        'QUEUED', 'RUNNING', 'WAITING_RETRY',
        'REVIEW_REQUIRED', 'COMPLETED', 'FAILED'
    )),
    AttemptCount INTEGER NOT NULL DEFAULT 0 CHECK (AttemptCount >= 0),
    MaxAttempts INTEGER NOT NULL CHECK (MaxAttempts > 0),
    AvailableAtUtc TEXT NOT NULL,
    LeaseToken TEXT,
    LeaseExpiresAtUtc TEXT,
    ErrorCode TEXT,
    CreatedAtUtc TEXT NOT NULL,
    UpdatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantId, JobId),
    UNIQUE (TenantId, ActorId, Operation, IdempotencyKey),
    FOREIGN KEY (TenantId, DocumentId)
        REFERENCES doc_Documents (TenantId, DocumentId),
    FOREIGN KEY (ProfileId, ProfileVersion)
        REFERENCES doc_MappingProfiles (ProfileId, Version)
);

CREATE INDEX IX_doc_DocumentJobs_Claim
    ON doc_DocumentJobs (TenantId, State, AvailableAtUtc);
CREATE INDEX IX_doc_DocumentJobs_LeaseExpiry
    ON doc_DocumentJobs (State, LeaseExpiresAtUtc);

CREATE TABLE doc_OutboxMessages (
    MessageId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    JobId TEXT NOT NULL,
    EventType TEXT NOT NULL,
    PayloadJson TEXT NOT NULL CHECK (json_valid(PayloadJson)),
    CreatedAtUtc TEXT NOT NULL,
    AvailableAtUtc TEXT NOT NULL,
    DeliveryAttempts INTEGER NOT NULL DEFAULT 0 CHECK (DeliveryAttempts >= 0),
    DeliveredAtUtc TEXT,
    FOREIGN KEY (TenantId, JobId)
        REFERENCES doc_DocumentJobs (TenantId, JobId)
);

CREATE INDEX IX_doc_OutboxMessages_Pending
    ON doc_OutboxMessages (AvailableAtUtc, CreatedAtUtc)
    WHERE DeliveredAtUtc IS NULL;

CREATE TABLE doc_JobTransitions (
    TransitionId INTEGER PRIMARY KEY,
    TenantId TEXT NOT NULL,
    JobId TEXT NOT NULL,
    FromState TEXT,
    ToState TEXT NOT NULL CHECK (ToState IN (
        'QUEUED', 'RUNNING', 'WAITING_RETRY',
        'REVIEW_REQUIRED', 'COMPLETED', 'FAILED'
    )),
    ActorKind TEXT NOT NULL,
    ActorId TEXT,
    AttemptCount INTEGER NOT NULL CHECK (AttemptCount >= 0),
    ReasonCode TEXT NOT NULL,
    CorrelationId TEXT,
    OccurredAtUtc TEXT NOT NULL,
    FOREIGN KEY (TenantId, JobId)
        REFERENCES doc_DocumentJobs (TenantId, JobId)
);

CREATE TABLE doc_OcrPageEvidence (
    EvidenceId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    JobId TEXT NOT NULL,
    PageNumber INTEGER NOT NULL CHECK (PageNumber > 0),
    Provider TEXT NOT NULL,
    ProviderVersion TEXT NOT NULL,
    EvidenceJson TEXT NOT NULL CHECK (json_valid(EvidenceJson)),
    Confidence REAL CHECK (Confidence BETWEEN 0.0 AND 1.0),
    CreatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantId, EvidenceId),
    FOREIGN KEY (TenantId, JobId)
        REFERENCES doc_DocumentJobs (TenantId, JobId)
);

CREATE TABLE doc_AiOutputs (
    AiOutputId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    JobId TEXT NOT NULL,
    Provider TEXT NOT NULL,
    ModelVersion TEXT NOT NULL,
    PromptVersion TEXT NOT NULL,
    JsonSchemaVersion TEXT NOT NULL,
    OutputJson TEXT NOT NULL CHECK (json_valid(OutputJson)),
    OutputSha256 TEXT NOT NULL CHECK (
        length(OutputSha256) = 64 AND OutputSha256 NOT GLOB '*[^0-9a-f]*'
    ),
    CreatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantId, AiOutputId),
    FOREIGN KEY (TenantId, JobId)
        REFERENCES doc_DocumentJobs (TenantId, JobId)
);

CREATE TABLE inv_Invoices (
    InvoiceId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    JobId TEXT NOT NULL,
    CanonicalSchemaVersion TEXT NOT NULL,
    InvoiceNumber TEXT,
    SupplierName TEXT,
    IssueDate TEXT,
    DueDate TEXT,
    Currency TEXT,
    SubtotalMinor INTEGER,
    TaxMinor INTEGER,
    TotalMinor INTEGER,
    ValidationState TEXT NOT NULL,
    CreatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantId, InvoiceId),
    UNIQUE (TenantId, JobId),
    FOREIGN KEY (TenantId, JobId)
        REFERENCES doc_DocumentJobs (TenantId, JobId)
);

CREATE TABLE inv_InvoiceItems (
    InvoiceItemId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    InvoiceId TEXT NOT NULL,
    LineNumber INTEGER NOT NULL CHECK (LineNumber > 0),
    Description TEXT,
    Quantity TEXT,
    Unit TEXT,
    UnitPriceMinor INTEGER,
    TaxMinor INTEGER,
    LineTotalMinor INTEGER,
    Currency TEXT,
    UNIQUE (TenantId, InvoiceItemId),
    UNIQUE (TenantId, InvoiceId, LineNumber),
    UNIQUE (TenantId, InvoiceId, InvoiceItemId),
    FOREIGN KEY (TenantId, InvoiceId)
        REFERENCES inv_Invoices (TenantId, InvoiceId)
);

CREATE TABLE inv_InvoiceFieldLineage (
    LineageId INTEGER PRIMARY KEY,
    TenantId TEXT NOT NULL,
    InvoiceId TEXT NOT NULL,
    InvoiceItemId TEXT,
    CanonicalFieldPath TEXT NOT NULL,
    OcrEvidenceId TEXT,
    AiOutputId TEXT,
    JsonPointer TEXT,
    PageNumber INTEGER,
    BoundingBoxJson TEXT CHECK (
        BoundingBoxJson IS NULL OR json_valid(BoundingBoxJson)
    ),
    Confidence REAL CHECK (Confidence BETWEEN 0.0 AND 1.0),
    TransformationVersion TEXT,
    CHECK (OcrEvidenceId IS NOT NULL OR AiOutputId IS NOT NULL),
    FOREIGN KEY (TenantId, InvoiceId)
        REFERENCES inv_Invoices (TenantId, InvoiceId),
    FOREIGN KEY (TenantId, InvoiceId, InvoiceItemId)
        REFERENCES inv_InvoiceItems (TenantId, InvoiceId, InvoiceItemId),
    FOREIGN KEY (TenantId, OcrEvidenceId)
        REFERENCES doc_OcrPageEvidence (TenantId, EvidenceId),
    FOREIGN KEY (TenantId, AiOutputId)
        REFERENCES doc_AiOutputs (TenantId, AiOutputId)
);

CREATE TABLE doc_OutputFiles (
    OutputId TEXT PRIMARY KEY NOT NULL,
    TenantId TEXT NOT NULL,
    JobId TEXT NOT NULL,
    ProfileId TEXT NOT NULL,
    ProfileVersion INTEGER NOT NULL,
    StorageObjectRef TEXT NOT NULL,
    Sha256 TEXT NOT NULL CHECK (
        length(Sha256) = 64 AND Sha256 NOT GLOB '*[^0-9a-f]*'
    ),
    MediaType TEXT NOT NULL,
    DownloadFileName TEXT NOT NULL,
    CreatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantId, JobId, ProfileId, ProfileVersion),
    FOREIGN KEY (TenantId, JobId)
        REFERENCES doc_DocumentJobs (TenantId, JobId),
    FOREIGN KEY (ProfileId, ProfileVersion)
        REFERENCES doc_MappingProfiles (ProfileId, Version)
);
```

Audit events use the existing v1 `aud_AuditEvents` table and reference a
`doc_DocumentJobs.JobId` through its entity fields; they are inserted in the
same transaction as the corresponding job/outbox mutation. Do not add a loose
tenant FK to v1 identity tables: verified tenant IDs are supplied by the
Platform trust boundary, and v1 intentionally contains no tenant catalog.

SQLite constraints should enforce the six state values
`QUEUED`, `RUNNING`, `WAITING_RETRY`, `REVIEW_REQUIRED`, `COMPLETED`,
`FAILED`; nonnegative attempts; fixed document type; required hashes; tenant
composite foreign keys; and append-only transition/output history. Index
`(TenantId, State, AvailableAtUtc)` for claims, lease expiry for recovery,
idempotency scope for create retries, and tenant/job for all status and output
reads. Enable foreign keys for every connection, consistent with the current
foundation.

The idempotency record and job are inserted atomically with the initial state
transition, audit event, and outbox message. A unique constraint arbitrates
concurrent same-key requests; after a conflict, compare fingerprints and return
the existing job only if they match. Mismatched bodies return 409. Retain the
key for at least as long as its job can be retried or queried.

Worker claim/lease updates are conditional on tenant/job/state and current
lease token. Expired leases are recoverable after a crash. Outbox and worker
delivery are at-least-once, and consumers deduplicate by stable job/stage/
version keys. There is no exactly-once claim across database, queue, model, or
storage side effects. Keep prompts, raw OCR, extracted values, and provider
diagnostics out of ordinary logs and bounded public error responses.

An eventual XLSX renderer must use only the template bound by the database
mapping profile, validate canonical types and totals, and neutralize
formula-injection strings before writing untrusted text into cells. This is a
future dependency; no renderer or formula handling is implemented by this
proposal.
