CREATE TABLE IF NOT EXISTS mst_DocumentTypes (
    DocumentTypeCode TEXT PRIMARY KEY,
    DisplayName TEXT NOT NULL UNIQUE,
    IsActive INTEGER NOT NULL CHECK (IsActive IN (0, 1)),
    RowVersion INTEGER NOT NULL DEFAULT 1 CHECK (RowVersion > 0)
);

CREATE TABLE IF NOT EXISTS doc_DocumentGroups (
    DocumentGroupId TEXT PRIMARY KEY,
    TenantReference TEXT NOT NULL,
    GroupName TEXT NOT NULL CHECK (length(trim(GroupName)) BETWEEN 1 AND 160),
    Description TEXT CHECK (Description IS NULL OR length(Description) <= 1000),
    CreatedByActorReference TEXT NOT NULL,
    CreatedAtUtc TEXT NOT NULL,
    UpdatedAtUtc TEXT,
    RowVersion INTEGER NOT NULL DEFAULT 1 CHECK (RowVersion > 0),
    UNIQUE (TenantReference, DocumentGroupId),
    UNIQUE (TenantReference, GroupName)
);

CREATE TABLE IF NOT EXISTS doc_Documents (
    DocumentId TEXT PRIMARY KEY,
    TenantReference TEXT NOT NULL,
    DocumentTypeCode TEXT NOT NULL REFERENCES mst_DocumentTypes(DocumentTypeCode),
    Sha256 TEXT NOT NULL CHECK (
        length(Sha256) = 64 AND Sha256 NOT GLOB '*[^0-9a-f]*'
    ),
    ContentType TEXT NOT NULL CHECK (ContentType = 'application/pdf'),
    ContentLength INTEGER NOT NULL CHECK (ContentLength BETWEEN 1 AND 20971520),
    CurrentVersionNumber INTEGER NOT NULL DEFAULT 1 CHECK (CurrentVersionNumber > 0),
    CreatedByActorReference TEXT NOT NULL,
    CreatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantReference, DocumentId),
    UNIQUE (TenantReference, Sha256),
    FOREIGN KEY (TenantReference, DocumentId, CurrentVersionNumber)
        REFERENCES doc_DocumentVersions(TenantReference, DocumentId, VersionNumber)
        DEFERRABLE INITIALLY DEFERRED
);

CREATE TABLE IF NOT EXISTS doc_DocumentVersions (
    DocumentVersionId TEXT PRIMARY KEY,
    TenantReference TEXT NOT NULL,
    DocumentId TEXT NOT NULL,
    VersionNumber INTEGER NOT NULL CHECK (VersionNumber > 0),
    PredecessorVersionId TEXT,
    Sha256 TEXT NOT NULL CHECK (
        length(Sha256) = 64 AND Sha256 NOT GLOB '*[^0-9a-f]*'
    ),
    IdempotencyKey TEXT CHECK (
        IdempotencyKey IS NULL OR length(IdempotencyKey) BETWEEN 1 AND 128
    ),
    RequestFingerprint TEXT CHECK (RequestFingerprint IS NULL OR (
        length(RequestFingerprint) = 64 AND RequestFingerprint NOT GLOB '*[^0-9a-f]*'
    )),
    ContentType TEXT NOT NULL CHECK (ContentType = 'application/pdf'),
    ContentLength INTEGER NOT NULL CHECK (ContentLength BETWEEN 1 AND 20971520),
    SanitizedFileName TEXT NOT NULL CHECK (length(SanitizedFileName) BETWEEN 1 AND 180),
    PrivateObjectReference TEXT NOT NULL UNIQUE,
    ReviewStatusCode TEXT NOT NULL DEFAULT 'PENDING_REVIEW'
        CHECK (ReviewStatusCode IN ('PENDING_REVIEW', 'APPROVED', 'REJECTED')),
    CreatedByActorReference TEXT NOT NULL,
    CreatedAtUtc TEXT NOT NULL,
    UNIQUE (TenantReference, DocumentVersionId),
    UNIQUE (TenantReference, DocumentId, VersionNumber),
    UNIQUE (TenantReference, Sha256),
    UNIQUE (TenantReference, DocumentId, DocumentVersionId),
    UNIQUE (TenantReference, DocumentId, CreatedByActorReference, IdempotencyKey),
    FOREIGN KEY (TenantReference, DocumentId)
        REFERENCES doc_Documents(TenantReference, DocumentId),
    FOREIGN KEY (TenantReference, DocumentId, PredecessorVersionId)
        REFERENCES doc_DocumentVersions(TenantReference, DocumentId, DocumentVersionId)
);

CREATE INDEX IF NOT EXISTS IX_doc_Documents_Tenant_Type_Created
    ON doc_Documents(TenantReference, DocumentTypeCode, CreatedAtUtc DESC);
CREATE INDEX IF NOT EXISTS IX_doc_DocumentVersions_Tenant_Document_Version
    ON doc_DocumentVersions(TenantReference, DocumentId, VersionNumber DESC);

CREATE TABLE IF NOT EXISTS doc_DocumentGroupMembers (
    TenantReference TEXT NOT NULL,
    DocumentGroupId TEXT NOT NULL,
    DocumentId TEXT NOT NULL,
    AddedByActorReference TEXT NOT NULL,
    AddedAtUtc TEXT NOT NULL,
    PRIMARY KEY (TenantReference, DocumentGroupId, DocumentId),
    FOREIGN KEY (TenantReference, DocumentGroupId)
        REFERENCES doc_DocumentGroups(TenantReference, DocumentGroupId),
    FOREIGN KEY (TenantReference, DocumentId)
        REFERENCES doc_Documents(TenantReference, DocumentId)
);

CREATE INDEX IF NOT EXISTS IX_doc_DocumentGroupMembers_Tenant_Document
    ON doc_DocumentGroupMembers(TenantReference, DocumentId);

CREATE TABLE IF NOT EXISTS doc_DocumentUploadBatches (
    UploadBatchId TEXT PRIMARY KEY,
    TenantReference TEXT NOT NULL,
    ActorReference TEXT NOT NULL,
    IdempotencyKey TEXT NOT NULL CHECK (length(IdempotencyKey) BETWEEN 1 AND 128),
    RequestFingerprint TEXT NOT NULL CHECK (
        length(RequestFingerprint) = 64 AND RequestFingerprint NOT GLOB '*[^0-9a-f]*'
    ),
    DocumentGroupId TEXT,
    StatusCode TEXT NOT NULL CHECK (StatusCode IN ('PROCESSING', 'COMPLETED', 'PARTIAL', 'FAILED')),
    CreatedAtUtc TEXT NOT NULL,
    CompletedAtUtc TEXT,
    UNIQUE (TenantReference, ActorReference, IdempotencyKey),
    UNIQUE (TenantReference, UploadBatchId),
    FOREIGN KEY (TenantReference, DocumentGroupId)
        REFERENCES doc_DocumentGroups(TenantReference, DocumentGroupId)
);

CREATE TABLE IF NOT EXISTS doc_DocumentUploadBatchItems (
    UploadBatchItemId TEXT PRIMARY KEY,
    TenantReference TEXT NOT NULL,
    UploadBatchId TEXT NOT NULL,
    ItemNumber INTEGER NOT NULL CHECK (ItemNumber > 0),
    DocumentTypeCode TEXT NOT NULL REFERENCES mst_DocumentTypes(DocumentTypeCode),
    SanitizedFileName TEXT NOT NULL CHECK (length(SanitizedFileName) BETWEEN 1 AND 180),
    Sha256 TEXT CHECK (Sha256 IS NULL OR (
        length(Sha256) = 64 AND Sha256 NOT GLOB '*[^0-9a-f]*'
    )),
    ContentLength INTEGER CHECK (ContentLength IS NULL OR ContentLength BETWEEN 0 AND 20971520),
    ContentType TEXT,
    PrivateObjectReference TEXT,
    PendingDocumentId TEXT,
    PendingDocumentVersionId TEXT,
    DocumentId TEXT,
    DocumentVersionId TEXT,
    VersionNumber INTEGER CHECK (VersionNumber IS NULL OR VersionNumber > 0),
    StatusCode TEXT NOT NULL CHECK (StatusCode IN ('PENDING', 'STORED', 'DUPLICATE', 'FAILED')),
    ResultCode TEXT,
    CHECK ((PendingDocumentId IS NULL AND PendingDocumentVersionId IS NULL)
        OR (PendingDocumentId IS NOT NULL AND PendingDocumentVersionId IS NOT NULL)),
    UNIQUE (TenantReference, UploadBatchId, ItemNumber),
    FOREIGN KEY (TenantReference, UploadBatchId)
        REFERENCES doc_DocumentUploadBatches(TenantReference, UploadBatchId),
    FOREIGN KEY (TenantReference, DocumentId)
        REFERENCES doc_Documents(TenantReference, DocumentId),
    FOREIGN KEY (TenantReference, DocumentVersionId)
        REFERENCES doc_DocumentVersions(TenantReference, DocumentVersionId)
);

CREATE INDEX IF NOT EXISTS IX_doc_DocumentUploadBatches_Tenant_Created
    ON doc_DocumentUploadBatches(TenantReference, CreatedAtUtc DESC);

CREATE TABLE IF NOT EXISTS doc_VersionReviewDecisions (
    ReviewDecisionId TEXT PRIMARY KEY,
    TenantReference TEXT NOT NULL,
    DocumentId TEXT NOT NULL,
    DocumentVersionId TEXT NOT NULL,
    DecisionCode TEXT NOT NULL CHECK (DecisionCode IN ('APPROVE', 'REJECT')),
    ActorReference TEXT NOT NULL,
    Reason TEXT CHECK (Reason IS NULL OR length(Reason) <= 1000),
    PolicyVersionId TEXT NOT NULL,
    OccurredAtUtc TEXT NOT NULL,
    UNIQUE (TenantReference, ReviewDecisionId),
    FOREIGN KEY (TenantReference, DocumentId)
        REFERENCES doc_Documents(TenantReference, DocumentId),
    FOREIGN KEY (TenantReference, DocumentId, DocumentVersionId)
        REFERENCES doc_DocumentVersions(TenantReference, DocumentId, DocumentVersionId)
);

CREATE INDEX IF NOT EXISTS IX_doc_VersionReviewDecisions_Tenant_Version
    ON doc_VersionReviewDecisions(TenantReference, DocumentVersionId, OccurredAtUtc DESC);

CREATE TRIGGER IF NOT EXISTS TR_doc_VersionReviewDecisions_NoUpdate
BEFORE UPDATE ON doc_VersionReviewDecisions
BEGIN
    SELECT RAISE(ABORT, 'Document review decisions are append-only');
END;

CREATE TRIGGER IF NOT EXISTS TR_doc_VersionReviewDecisions_NoDelete
BEFORE DELETE ON doc_VersionReviewDecisions
BEGIN
    SELECT RAISE(ABORT, 'Document review decisions are append-only');
END;

CREATE TABLE IF NOT EXISTS cfg_DocumentManagementConfigVersions (
    ConfigVersionId TEXT PRIMARY KEY,
    ScopeCode TEXT NOT NULL CHECK (ScopeCode IN ('PLATFORM', 'TENANT')),
    TenantReference TEXT,
    ConfigTypeCode TEXT NOT NULL CHECK (
        ConfigTypeCode IN ('MASTER_DATA', 'UPLOAD_POLICY', 'REVIEW_POLICY')
    ),
    ConfigKey TEXT NOT NULL,
    VersionNumber INTEGER NOT NULL CHECK (VersionNumber > 0),
    StatusCode TEXT NOT NULL CHECK (StatusCode IN ('DRAFT', 'PUBLISHED')),
    ConfigurationJson TEXT NOT NULL CHECK (json_valid(ConfigurationJson)),
    CreatedByActorReference TEXT NOT NULL,
    CreatedAtUtc TEXT NOT NULL,
    UpdatedByActorReference TEXT,
    UpdatedAtUtc TEXT,
    PublishedByActorReference TEXT,
    PublishedAtUtc TEXT,
    CHECK ((ScopeCode = 'PLATFORM' AND TenantReference IS NULL)
        OR (ScopeCode = 'TENANT' AND TenantReference IS NOT NULL)),
    UNIQUE (ScopeCode, TenantReference, ConfigTypeCode, ConfigKey, VersionNumber)
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_cfg_DocumentConfig_PlatformVersion
    ON cfg_DocumentManagementConfigVersions(ConfigTypeCode, ConfigKey, VersionNumber)
    WHERE ScopeCode = 'PLATFORM';
CREATE UNIQUE INDEX IF NOT EXISTS UX_cfg_DocumentConfig_TenantVersion
    ON cfg_DocumentManagementConfigVersions(
        TenantReference, ConfigTypeCode, ConfigKey, VersionNumber
    )
    WHERE ScopeCode = 'TENANT';
CREATE INDEX IF NOT EXISTS IX_cfg_DocumentConfig_Scope_Status
    ON cfg_DocumentManagementConfigVersions(
        ScopeCode, TenantReference, ConfigTypeCode, ConfigKey, StatusCode, VersionNumber DESC
    );

CREATE TRIGGER IF NOT EXISTS TR_cfg_DocumentConfig_PublishedImmutable
BEFORE UPDATE ON cfg_DocumentManagementConfigVersions
WHEN OLD.StatusCode = 'PUBLISHED'
BEGIN
    SELECT RAISE(ABORT, 'Published document configuration is immutable');
END;

CREATE TABLE IF NOT EXISTS doc_DocumentAuditEvents (
    DocumentAuditEventId TEXT PRIMARY KEY,
    ScopeCode TEXT NOT NULL CHECK (ScopeCode IN ('PLATFORM', 'TENANT')),
    TenantReference TEXT,
    ActorServiceAccountId TEXT NOT NULL REFERENCES iam_ServiceAccounts(ServiceAccountId),
    ActorReference TEXT NOT NULL,
    ActionCode TEXT NOT NULL,
    EntityType TEXT NOT NULL,
    EntityIdentifier TEXT,
    Outcome TEXT NOT NULL CHECK (Outcome IN ('success', 'failure')),
    SafeMetadataJson TEXT CHECK (SafeMetadataJson IS NULL OR json_valid(SafeMetadataJson)),
    CorrelationId TEXT,
    OccurredAtUtc TEXT NOT NULL,
    CHECK ((ScopeCode = 'PLATFORM' AND TenantReference IS NULL)
        OR (ScopeCode = 'TENANT' AND TenantReference IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS IX_doc_DocumentAuditEvents_Tenant_Occurred
    ON doc_DocumentAuditEvents(ScopeCode, TenantReference, OccurredAtUtc DESC);
CREATE INDEX IF NOT EXISTS IX_doc_DocumentAuditEvents_Tenant_Entity
    ON doc_DocumentAuditEvents(ScopeCode, TenantReference, EntityType, EntityIdentifier);

CREATE TRIGGER IF NOT EXISTS TR_doc_DocumentAuditEvents_NoUpdate
BEFORE UPDATE ON doc_DocumentAuditEvents
BEGIN
    SELECT RAISE(ABORT, 'Document audit events are append-only');
END;

CREATE TRIGGER IF NOT EXISTS TR_doc_DocumentAuditEvents_NoDelete
BEFORE DELETE ON doc_DocumentAuditEvents
BEGIN
    SELECT RAISE(ABORT, 'Document audit events are append-only');
END;

PRAGMA user_version = 2;
