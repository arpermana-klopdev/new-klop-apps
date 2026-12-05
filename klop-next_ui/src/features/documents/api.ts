export type DocumentReviewStatus = "PENDING_REVIEW" | "APPROVED" | "REJECTED";

export type DocumentListItem = {
  documentId: string;
  documentTypeCode: string;
  fileName: string;
  groupIds: string[];
  latestVersion: number;
  latestReviewStatus: DocumentReviewStatus;
  createdAtUtc: string;
  updatedAtUtc: string;
};

export type DocumentPage = {
  items: DocumentListItem[];
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  reviewStatuses: DocumentReviewStatus[];
};

export type DocumentGroup = {
  groupId: string;
  name: string;
  documentIds: string[];
  updatedAtUtc: string;
  rowVersion: string;
};

export type DocumentGroupDetail = DocumentGroup & {
  documents: DocumentListItem[];
};

export type DocumentManagementCapabilities = {
  canReadDocuments: boolean;
  canUploadDocuments: boolean;
  canManageGroups: boolean;
  canPreviewVersions: boolean;
  canReviewVersions: boolean;
};

export type DocumentVersion = {
  documentVersionId: string;
  versionNumber: number;
  fileName: string;
  reviewStatus: DocumentReviewStatus;
  createdAtUtc: string;
};

export type DocumentReviewDecision = {
  reviewDecisionId: string;
  documentVersionId: string;
  decision: "APPROVE" | "REJECT";
  reason: string;
  decidedAtUtc: string;
};

export type DocumentType = {
  code: string;
  label: string;
};

export type DocumentUploadPolicy = {
  allowedMimeTypes: string[];
  maxFileCount: number;
  maxFileBytes: number;
  maxTotalBytes: number;
};

export type DocumentUploadOutcome = {
  fileName: string;
  outcome: "SUCCESS" | "DUPLICATE" | "FAILED" | "PARTIAL";
  documentId?: string;
  documentVersionId?: string;
  message?: string;
};

export type DocumentListFilters = {
  search?: string;
  documentTypeCode?: string;
  groupId?: string;
  reviewStatus?: DocumentReviewStatus;
  pageNumber: number;
  pageSize: number;
};

export type DocumentUploadRequest = {
  files: File[];
  documentTypeCodes: string[];
  groupId?: string;
  idempotencyKey: string;
};

export type DocumentManagementOperation =
  | "tenant-capabilities"
  | "document-types-and-upload-policy"
  | "document-list-and-details"
  | "private-version-preview"
  | "document-intake-and-upload-outcomes"
  | "document-groups-and-membership"
  | "persisted-upload-history"
  | "version-upload-and-review";

export const documentManagementOperations: readonly DocumentManagementOperation[] = [
  "tenant-capabilities",
  "document-types-and-upload-policy",
  "document-list-and-details",
  "private-version-preview",
  "document-intake-and-upload-outcomes",
  "document-groups-and-membership",
  "persisted-upload-history",
  "version-upload-and-review",
];

export type DocumentManagementAvailability =
  | {
      state: "available";
      missingOperations: readonly [];
    }
  | {
      state: "unavailable";
      missingOperations: readonly DocumentManagementOperation[];
    };

export class DocumentManagementUnavailableError extends Error {
  readonly code = "PLATFORM_DOCUMENT_GATEWAY_UNAVAILABLE";
  readonly status = 503;

  constructor(readonly operation: DocumentManagementOperation) {
    super(`The Platform API does not publish ${operation} for tenant documents.`);
    this.name = "DocumentManagementUnavailableError";
  }
}

export interface DocumentManagementApi {
  readonly availability: DocumentManagementAvailability;
  getCapabilities(tenantId: string, signal?: AbortSignal): Promise<DocumentManagementCapabilities>;
  getDocumentTypes(tenantId: string, signal?: AbortSignal): Promise<DocumentType[]>;
  listDocuments(
    tenantId: string,
    filters: DocumentListFilters,
    signal?: AbortSignal,
  ): Promise<DocumentPage>;
  getDocument(tenantId: string, documentId: string, signal?: AbortSignal): Promise<{
    document: DocumentListItem;
    versions: DocumentVersion[];
    reviewHistory: DocumentReviewDecision[];
  }>;
  getGroup(tenantId: string, groupId: string, signal?: AbortSignal): Promise<DocumentGroupDetail>;
  getUploadPolicy(tenantId: string, signal?: AbortSignal): Promise<DocumentUploadPolicy>;
  uploadDocuments(
    tenantId: string,
    request: DocumentUploadRequest,
    signal?: AbortSignal,
  ): Promise<DocumentUploadOutcome[]>;
  listGroups(tenantId: string, signal?: AbortSignal): Promise<DocumentGroup[]>;
  saveGroup(
    tenantId: string,
    group: Pick<DocumentGroup, "name"> & Partial<Pick<DocumentGroup, "groupId" | "rowVersion">>,
    signal?: AbortSignal,
  ): Promise<DocumentGroup>;
  setGroupMembership(
    tenantId: string,
    groupId: string,
    documentId: string,
    member: boolean,
    signal?: AbortSignal,
  ): Promise<void>;
  uploadVersion(
    tenantId: string,
    documentId: string,
    file: File,
    idempotencyKey: string,
    signal?: AbortSignal,
  ): Promise<DocumentVersion>;
  getPrivateVersionPdf(
    tenantId: string,
    documentVersionId: string,
    signal?: AbortSignal,
  ): Promise<Blob>;
  decideReview(
    tenantId: string,
    documentVersionId: string,
    decision: DocumentReviewDecision["decision"],
    reason: string,
    signal?: AbortSignal,
  ): Promise<DocumentReviewDecision>;
}

function unavailable(operation: DocumentManagementOperation): never {
  throw new DocumentManagementUnavailableError(operation);
}

export const unavailableDocumentManagementApi: DocumentManagementApi = {
  availability: {
    state: "unavailable",
    missingOperations: documentManagementOperations,
  },
  getCapabilities: async () => unavailable("tenant-capabilities"),
  getDocumentTypes: async () => unavailable("document-types-and-upload-policy"),
  listDocuments: async () => unavailable("document-list-and-details"),
  getDocument: async () => unavailable("document-list-and-details"),
  getGroup: async () => unavailable("document-groups-and-membership"),
  getUploadPolicy: async () => unavailable("document-types-and-upload-policy"),
  uploadDocuments: async () => unavailable("document-intake-and-upload-outcomes"),
  listGroups: async () => unavailable("document-groups-and-membership"),
  saveGroup: async () => unavailable("document-groups-and-membership"),
  setGroupMembership: async () => unavailable("document-groups-and-membership"),
  uploadVersion: async () => unavailable("version-upload-and-review"),
  getPrivateVersionPdf: async () => unavailable("private-version-preview"),
  decideReview: async () => unavailable("version-upload-and-review"),
};
