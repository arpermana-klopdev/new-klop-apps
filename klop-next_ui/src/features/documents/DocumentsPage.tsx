import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  ArrowLeft,
  ArrowUpRight,
  FileText,
  FolderClosed,
  History,
  LockKeyhole,
  Plus,
  RefreshCw,
  Upload,
} from "lucide-react";
import { useCallback, useEffect, useMemo, useRef, useState, type Dispatch, type MutableRefObject, type SetStateAction } from "react";
import { useAuth } from "../../app/AuthContext";
import { toApiRequestError } from "../../api/client";
import { getMyTenants } from "../../api/tenants";
import type { TenantSummary } from "../../api/contracts";
import { Button, Dialog, Field, Notice, PageHeading, StatusBadge, TextInput } from "../../components/ui";
import { TermsPdfViewer } from "../auth/TermsPdfViewer";
import {
  DocumentManagementUnavailableError,
  unavailableDocumentManagementApi,
  type DocumentGroup,
  type DocumentListFilters,
  type DocumentListItem,
  type DocumentManagementApi,
  type DocumentManagementCapabilities,
  type DocumentReviewStatus,
  type DocumentType,
  type DocumentUploadOutcome,
  type DocumentUploadPolicy,
  type DocumentVersion,
} from "./api";

type WorkspaceTab = "documents" | "groups" | "uploads";
export type DocumentWorkspaceContext = { actorId: string; tenantId: string };
type WorkspaceContext = DocumentWorkspaceContext;
type UploadItem = { key: string; file: File; documentTypeCode: string };

const pageSize = 10;

const tabs: Array<{ id: WorkspaceTab; label: string; icon: typeof FileText }> = [
  { id: "documents", label: "All Documents", icon: FileText },
  { id: "groups", label: "Document Groups", icon: FolderClosed },
  { id: "uploads", label: "Upload History", icon: History },
];

export function validateDocumentUpload(
  items: UploadItem[],
  policy: DocumentUploadPolicy,
): string | null {
  if (!items.length) return "Select at least one PDF.";
  if (items.length > policy.maxFileCount) return `Select no more than ${policy.maxFileCount} files.`;
  if (items.some((item) => !item.documentTypeCode)) return "Choose a document type for every file.";
  if (items.some((item) => !policy.allowedMimeTypes.includes(item.file.type))) {
    return "One or more files have a type that is not allowed by the published upload policy.";
  }
  if (items.some((item) => item.file.size > policy.maxFileBytes)) {
    return `Each file must be no larger than ${formatBytes(policy.maxFileBytes)}.`;
  }
  const totalBytes = items.reduce((total, item) => total + item.file.size, 0);
  if (totalBytes > policy.maxTotalBytes) {
    return `The selected files exceed the ${formatBytes(policy.maxTotalBytes)} total upload limit.`;
  }
  return null;
}

function formatBytes(bytes: number): string {
  if (bytes < 1024 * 1024) return `${Math.ceil(bytes / 1024)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function formatDate(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? "Date unavailable" : date.toLocaleString();
}

function scopeKey(context: WorkspaceContext): readonly string[] {
  return ["documents", context.actorId, context.tenantId];
}

const uploadFileIds = new WeakMap<File, string>();

function requestFileId(file: File): string {
  let id = uploadFileIds.get(file);
  if (!id) {
    id = crypto.randomUUID();
    uploadFileIds.set(file, id);
  }
  return id;
}

function ErrorNotice({ error }: { error: unknown }) {
  const apiError = toApiRequestError(error);
  return <Notice>{apiError.message}</Notice>;
}

function PdfPreview({
  gateway,
  context,
  version,
}: {
  gateway: DocumentManagementApi;
  context: WorkspaceContext;
  version: DocumentVersion;
}) {
  const [objectUrl, setObjectUrl] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const onLoad = useCallback(() => setError(null), []);
  const onViewerError = useCallback(() => setError("The PDF could not be rendered."), []);

  useEffect(() => {
    const controller = new AbortController();
    let active = true;
    let currentUrl: string | null = null;
    setObjectUrl(null);
    setError(null);
    void gateway.getPrivateVersionPdf(context.tenantId, version.documentVersionId, controller.signal)
      .then((blob) => {
        if (!active) return;
        if (blob.type !== "application/pdf") throw new Error("The private preview was not a PDF.");
        currentUrl = URL.createObjectURL(blob);
        setObjectUrl(currentUrl);
      })
      .catch((requestError: unknown) => {
        if (!active || controller.signal.aborted) return;
        setError(toApiRequestError(requestError).message);
      });
    return () => {
      active = false;
      controller.abort();
      if (currentUrl) URL.revokeObjectURL(currentUrl);
    };
  }, [context.tenantId, gateway, version.documentVersionId]);

  return (
    <div className="mt-4">
      {error && <Notice>{error}</Notice>}
      {objectUrl ? (
        <TermsPdfViewer
          documentUrl={objectUrl}
          documentTitle={version.fileName}
          onDocumentLoad={onLoad}
          onDocumentError={onViewerError}
        />
      ) : !error ? (
        <p role="status" className="rounded-xl bg-slate-50 p-4 text-sm text-slate-500 dark:bg-slate-950">
          Loading private PDF preview…
        </p>
      ) : null}
    </div>
  );
}

function DocumentDetail({
  gateway,
  context,
  document,
  capabilities,
  documentTypes,
  uploadPolicy,
  onBack,
}: {
  gateway: DocumentManagementApi;
  context: WorkspaceContext;
  document: DocumentListItem;
  capabilities: DocumentManagementCapabilities;
  documentTypes: DocumentType[];
  uploadPolicy?: DocumentUploadPolicy;
  onBack: () => void;
}) {
  const queryClient = useQueryClient();
  const [selectedVersionId, setSelectedVersionId] = useState<string | null>(null);
  const [reviewOpen, setReviewOpen] = useState(false);
  const [reviewReason, setReviewReason] = useState("");
  const [reviewDecision, setReviewDecision] = useState<"APPROVE" | "REJECT">("APPROVE");
  const [newVersionFile, setNewVersionFile] = useState<File | null>(null);
  const [versionError, setVersionError] = useState<string | null>(null);
  const detailKey = [...scopeKey(context), "detail", document.documentId] as const;
  const detailQuery = useQuery({
    queryKey: detailKey,
    queryFn: ({ signal }) => gateway.getDocument(context.tenantId, document.documentId, signal),
  });
  const detail = detailQuery.data;
  const versions = useMemo(
    () => [...(detail?.versions ?? [])].sort((a, b) => b.versionNumber - a.versionNumber),
    [detail?.versions],
  );
  const selectedVersion = versions.find((version) => version.documentVersionId === selectedVersionId)
    ?? versions[0];
  const versionValidation = newVersionFile && uploadPolicy
    ? validateDocumentUpload([{ key: "new-version", file: newVersionFile, documentTypeCode: detail?.document.documentTypeCode ?? document.documentTypeCode }], uploadPolicy)
    : null;

  useEffect(() => {
    if (!selectedVersionId && versions[0]) setSelectedVersionId(versions[0].documentVersionId);
  }, [selectedVersionId, versions]);

  const decisionMutation = useMutation({
    mutationFn: ({ decision, reason }: { decision: "APPROVE" | "REJECT"; reason: string }) =>
      gateway.decideReview(context.tenantId, selectedVersion!.documentVersionId, decision, reason),
    onSuccess: async () => {
      setReviewOpen(false);
      setReviewReason("");
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: detailKey }),
        queryClient.invalidateQueries({ queryKey: [...scopeKey(context), "list"] }),
      ]);
    },
    onError: async (error) => {
      if (toApiRequestError(error).status === 409) {
        await queryClient.invalidateQueries({ queryKey: detailKey });
      }
    },
  });
  const versionMutation = useMutation({
    mutationFn: ({ file, idempotencyKey }: { file: File; idempotencyKey: string }) =>
      gateway.uploadVersion(context.tenantId, document.documentId, file, idempotencyKey),
    onSuccess: async (created) => {
      setNewVersionFile(null);
      setVersionError(null);
      setSelectedVersionId(created.documentVersionId);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: detailKey }),
        queryClient.invalidateQueries({ queryKey: [...scopeKey(context), "list"] }),
      ]);
    },
    onError: (error) => setVersionError(toApiRequestError(error).message),
  });

  if (detailQuery.isPending) {
    return <p role="status" className="p-6 text-sm text-slate-500">Loading document details…</p>;
  }
  if (detailQuery.isError || !detail) {
    return <div className="space-y-4"><Button variant="secondary" onClick={onBack}><ArrowLeft className="size-4" />Back to documents</Button><ErrorNotice error={detailQuery.error} /><Button variant="secondary" onClick={() => void detailQuery.refetch()}>Retry</Button></div>;
  }

  const selectedDecision = detail.reviewHistory.filter(
    (decision) => decision.documentVersionId === selectedVersion?.documentVersionId,
  );

  return (
    <div className="space-y-5">
      <Button variant="secondary" size="sm" onClick={onBack}><ArrowLeft aria-hidden="true" className="size-4" />All documents</Button>
      <section className="rounded-2xl border border-slate-200 bg-white p-5 dark:border-slate-800 dark:bg-slate-900">
        <h2 className="text-xl font-bold">{detail.document.fileName}</h2>
        <p className="mt-1 text-sm text-slate-500">{documentTypes.find((type) => type.code === detail.document.documentTypeCode)?.label ?? detail.document.documentTypeCode}</p>
        <div className="mt-4 flex flex-wrap items-end gap-3">
          <label className="grid gap-1 text-xs font-medium">
            Exact version
            <select
              aria-label="Exact version"
              className="field-control min-w-48"
              value={selectedVersion?.documentVersionId ?? ""}
              onChange={(event) => setSelectedVersionId(event.target.value)}
            >
              {versions.map((version) => (
                <option key={version.documentVersionId} value={version.documentVersionId}>
                  v{version.versionNumber} · {version.reviewStatus} · {formatDate(version.createdAtUtc)}
                </option>
              ))}
            </select>
          </label>
          {selectedVersion && <StatusBadge value={selectedVersion.reviewStatus} />}
          {selectedVersion?.reviewStatus === "PENDING_REVIEW" && capabilities.canReviewVersions && (
            <Button size="sm" onClick={() => setReviewOpen(true)}>Review this version</Button>
          )}
        </div>

        {selectedVersion && capabilities.canPreviewVersions ? (
          <PdfPreview gateway={gateway} context={context} version={selectedVersion} />
        ) : selectedVersion ? (
          <p className="mt-4"><Notice>Private preview permission is not available for this version.</Notice></p>
        ) : null}

        {capabilities.canUploadDocuments && uploadPolicy && (
        <form
            className="mt-5 flex flex-wrap items-end gap-3 border-t border-slate-100 pt-4 dark:border-slate-800"
            onSubmit={(event) => {
              event.preventDefault();
              if (!newVersionFile || versionValidation) return;
              versionMutation.mutate({
                file: newVersionFile,
                idempotencyKey: requestFileId(newVersionFile),
              });
            }}
          >
            <label className="grid gap-1 text-xs font-medium">
              Upload a new immutable version
              <input
                type="file"
                accept="application/pdf"
                aria-label="Upload a new version PDF"
                onChange={(event) => setNewVersionFile(event.target.files?.[0] ?? null)}
                className="max-w-full text-xs"
              />
            </label>
            {newVersionFile && versionValidation && <p role="alert" className="w-full text-sm text-rose-700 dark:text-rose-300">{versionValidation}</p>}
            <Button size="sm" type="submit" disabled={!newVersionFile || Boolean(versionValidation) || versionMutation.isPending}>
              {versionMutation.isPending ? "Uploading…" : "Upload new version"}
            </Button>
            {versionError && <p role="alert" className="w-full text-sm text-rose-700 dark:text-rose-300">{versionError}</p>}
          </form>
        )}
      </section>

      <section className="rounded-2xl border border-slate-200 bg-white p-5 dark:border-slate-800 dark:bg-slate-900">
        <h3 className="font-semibold">Version review history</h3>
        {!selectedDecision.length ? (
          <p className="mt-3 text-sm text-slate-500">No review decisions are recorded for this version.</p>
        ) : (
          <ol className="mt-3 space-y-3">
            {selectedDecision.map((entry) => (
              <li key={entry.reviewDecisionId} className="rounded-xl bg-slate-50 p-3 text-sm dark:bg-slate-950">
                <p className="font-semibold">{entry.decision} · {formatDate(entry.decidedAtUtc)}</p>
                <p className="mt-1 text-slate-500">{entry.reason}</p>
              </li>
            ))}
          </ol>
        )}
      </section>

      <Dialog
        open={reviewOpen}
        onOpenChange={setReviewOpen}
        title={`${reviewDecision === "APPROVE" ? "Approve" : "Reject"} exact version`}
        description={`Decision applies only to version ${selectedVersion?.versionNumber ?? ""}.`}
      >
        <form
          className="space-y-4"
          onSubmit={(event) => {
            event.preventDefault();
            if (selectedVersion && reviewReason.trim()) {
              decisionMutation.mutate({ decision: reviewDecision, reason: reviewReason.trim() });
            }
          }}
        >
          <Field label="Decision" htmlFor="review-decision">
            <select id="review-decision" className="field-control" value={reviewDecision} onChange={(event) => setReviewDecision(event.target.value as "APPROVE" | "REJECT")}>
              <option value="APPROVE">Approve</option>
              <option value="REJECT">Reject</option>
            </select>
          </Field>
          <Field label="Reason" htmlFor="review-reason" hint="A reason is required and will be recorded in review history.">
            <textarea id="review-reason" className="field-control min-h-24" value={reviewReason} maxLength={1000} required onChange={(event) => setReviewReason(event.target.value)} />
          </Field>
          {decisionMutation.isError && <ErrorNotice error={decisionMutation.error} />}
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => setReviewOpen(false)}>Cancel</Button>
            <Button type="submit" disabled={!reviewReason.trim() || decisionMutation.isPending || !selectedVersion}>
              {decisionMutation.isPending ? "Saving decision…" : `Confirm ${reviewDecision.toLowerCase()}`}
            </Button>
          </div>
        </form>
      </Dialog>
    </div>
  );
}

function DocumentsList({
  gateway,
  context,
  capabilities,
  documentTypes,
  onSelect,
}: {
  gateway: DocumentManagementApi;
  context: WorkspaceContext;
  capabilities: DocumentManagementCapabilities;
  documentTypes: DocumentType[];
  onSelect: (document: DocumentListItem) => void;
}) {
  const [search, setSearch] = useState("");
  const [typeCode, setTypeCode] = useState("");
  const [groupId, setGroupId] = useState("");
  const [reviewStatus, setReviewStatus] = useState("");
  const [pageNumber, setPageNumber] = useState(1);
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const queryClient = useQueryClient();
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(search.trim());
      setPageNumber(1);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [search]);
  const filters: DocumentListFilters = {
    search: debouncedSearch || undefined,
    documentTypeCode: typeCode || undefined,
    groupId: groupId || undefined,
    reviewStatus: (reviewStatus || undefined) as DocumentReviewStatus | undefined,
    pageNumber,
    pageSize,
  };
  const listQuery = useQuery({
    queryKey: [...scopeKey(context), "list", filters],
    queryFn: ({ signal }) => gateway.listDocuments(context.tenantId, filters, signal),
    enabled: capabilities.canReadDocuments,
  });
  const groupsQuery = useQuery({
    queryKey: [...scopeKey(context), "groups"],
    queryFn: ({ signal }) => gateway.listGroups(context.tenantId, signal),
    enabled: capabilities.canReadDocuments,
  });
  const page = listQuery.data;

  return (
    <section className="overflow-hidden rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
      <div className="grid gap-3 border-b border-slate-100 p-4 dark:border-slate-800 sm:grid-cols-2 lg:grid-cols-4">
        <label className="grid gap-1 text-xs font-medium">Search documents
          <TextInput value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Filename or version" />
        </label>
        <label className="grid gap-1 text-xs font-medium">Document type
          <select aria-label="Filter by document type" className="field-control" value={typeCode} onChange={(event) => { setTypeCode(event.target.value); setPageNumber(1); }}>
            <option value="">All types</option>
            {documentTypes.map((type) => <option key={type.code} value={type.code}>{type.label}</option>)}
          </select>
        </label>
        <label className="grid gap-1 text-xs font-medium">Review status
          <select aria-label="Filter by review status" className="field-control" value={reviewStatus} onChange={(event) => { setReviewStatus(event.target.value); setPageNumber(1); }}>
            <option value="">All statuses</option>
            {page?.reviewStatuses.map((status) => <option key={status} value={status}>{status}</option>)}
          </select>
        </label>
        <label className="grid gap-1 text-xs font-medium">Group
          <select aria-label="Filter by group" className="field-control" value={groupId} onChange={(event) => { setGroupId(event.target.value); setPageNumber(1); }}>
            <option value="">All groups</option>
            {groupsQuery.data?.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}
          </select>
        </label>
      </div>
      {!capabilities.canReadDocuments ? (
        <p className="p-6 text-sm text-slate-500">Document read permission is not available.</p>
      ) : listQuery.isPending ? (
        <p role="status" className="p-6 text-sm text-slate-500">Loading documents…</p>
      ) : listQuery.isError ? (
        <div className="space-y-3 p-5"><ErrorNotice error={listQuery.error} /><Button variant="secondary" onClick={() => void listQuery.refetch()}>Retry</Button></div>
      ) : !page?.items.length ? (
        <p className="p-8 text-center text-sm text-slate-500">No documents were returned for these filters.</p>
      ) : (
        <>
          <div className="hidden overflow-x-auto sm:block">
            <table className="w-full min-w-[760px] text-left text-sm">
              <thead className="bg-slate-50 text-xs uppercase text-slate-500 dark:bg-slate-950/60"><tr>
                <th scope="col" className="px-5 py-3">Document</th><th scope="col" className="px-5 py-3">Type</th><th scope="col" className="px-5 py-3">Version</th><th scope="col" className="px-5 py-3">Review status</th><th scope="col" className="px-5 py-3">Updated</th><th scope="col" className="px-5 py-3">Action</th>
              </tr></thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {page.items.map((item) => <tr key={item.documentId}>
                  <td className="px-5 py-4 font-medium">{item.fileName}</td>
                  <td className="px-5 py-4">{documentTypes.find((type) => type.code === item.documentTypeCode)?.label ?? item.documentTypeCode}</td>
                  <td className="px-5 py-4">v{item.latestVersion}</td>
                  <td className="px-5 py-4"><StatusBadge value={item.latestReviewStatus} /></td>
                  <td className="px-5 py-4 text-xs text-slate-500">{formatDate(item.updatedAtUtc)}</td>
                  <td className="px-5 py-4"><Button size="sm" variant="ghost" onClick={() => onSelect(item)}>View details</Button></td>
                </tr>)}
              </tbody>
            </table>
          </div>
          <div className="space-y-3 p-4 sm:hidden">
            {page.items.map((item) => <article key={item.documentId} className="rounded-xl border border-slate-200 p-4 dark:border-slate-800">
              <h3 className="font-semibold">{item.fileName}</h3>
              <p className="mt-1 text-xs text-slate-500">{documentTypes.find((type) => type.code === item.documentTypeCode)?.label ?? item.documentTypeCode} · v{item.latestVersion}</p>
              <div className="mt-3 flex items-center justify-between"><StatusBadge value={item.latestReviewStatus} /><Button size="sm" variant="secondary" onClick={() => onSelect(item)}>Details</Button></div>
            </article>)}
          </div>
          <div className="flex items-center justify-between border-t border-slate-100 px-5 py-3 text-xs dark:border-slate-800">
            <span>Page {page.pageNumber} of {Math.max(1, Math.ceil(page.totalCount / page.pageSize))} · {page.totalCount} documents</span>
            <div className="flex gap-2">
              <Button size="sm" variant="secondary" disabled={page.pageNumber <= 1 || listQuery.isFetching} onClick={() => setPageNumber((current) => Math.max(1, current - 1))}>Previous</Button>
              <Button size="sm" variant="secondary" disabled={page.pageNumber * page.pageSize >= page.totalCount || listQuery.isFetching} onClick={() => setPageNumber((current) => current + 1)}>Next</Button>
              <Button size="sm" variant="ghost" aria-label="Refresh documents" onClick={() => void queryClient.invalidateQueries({ queryKey: [...scopeKey(context), "list"] })}><RefreshCw className="size-4" /></Button>
            </div>
          </div>
        </>
      )}
    </section>
  );
}

function UploadPanel({
  gateway,
  context,
  capabilities,
  documentTypes,
  policy,
  groups,
  items,
  setItems,
  groupId,
  setGroupId,
  idempotencyKeys,
  onOutcomes,
}: {
  gateway: DocumentManagementApi;
  context: WorkspaceContext;
  capabilities: DocumentManagementCapabilities;
  documentTypes: DocumentType[];
  policy: DocumentUploadPolicy;
  groups: DocumentGroup[];
  items: UploadItem[];
  setItems: Dispatch<SetStateAction<UploadItem[]>>;
  groupId: string;
  setGroupId: Dispatch<SetStateAction<string>>;
  idempotencyKeys: MutableRefObject<Map<string, string>>;
  onOutcomes: (outcomes: DocumentUploadOutcome[]) => void;
}) {
  const [submitError, setSubmitError] = useState<unknown>(null);
  const queryClient = useQueryClient();
  const mutation = useMutation({
    mutationFn: async (request: { items: UploadItem[]; groupId: string }) => {
      const signature = JSON.stringify({
        files: request.items.map(({ file, documentTypeCode }) => [
        requestFileId(file), documentTypeCode,
        ]),
        groupId: request.groupId,
      });
      let idempotencyKey = idempotencyKeys.current.get(signature);
      if (!idempotencyKey) {
        idempotencyKey = crypto.randomUUID();
        idempotencyKeys.current.set(signature, idempotencyKey);
      }
      return gateway.uploadDocuments(context.tenantId, {
        files: request.items.map((item) => item.file),
        documentTypeCodes: request.items.map((item) => item.documentTypeCode),
        groupId: request.groupId || undefined,
        idempotencyKey,
      });
    },
    onSuccess: async (outcomes) => {
      setSubmitError(null);
      onOutcomes(outcomes);
      await queryClient.invalidateQueries({ queryKey: [...scopeKey(context), "list"] });
    },
    onError: (error) => setSubmitError(error),
  });

  function addFiles(files: FileList | File[]) {
    const additions = Array.from(files).map((file) => ({
      key: crypto.randomUUID(),
      file,
      documentTypeCode: "",
    }));
    setItems((current) => [...current, ...additions]);
  }

  if (!capabilities.canUploadDocuments) {
    return <p className="rounded-xl border border-slate-200 p-5 text-sm text-slate-500 dark:border-slate-800">Upload permission is not available.</p>;
  }
  const validation = validateDocumentUpload(items, policy);
  return (
    <section className="space-y-4 rounded-2xl border border-slate-200 bg-white p-5 dark:border-slate-800 dark:bg-slate-900">
      <div>
        <h2 className="font-semibold">Upload PDF documents</h2>
        <p className="mt-1 text-xs text-slate-500">Policy permits {policy.maxFileCount} files · {formatBytes(policy.maxFileBytes)} each · {formatBytes(policy.maxTotalBytes)} total.</p>
      </div>
      <label
        className="grid min-h-28 cursor-pointer place-items-center rounded-xl border-2 border-dashed border-slate-300 p-4 text-center text-sm text-slate-500 hover:border-brand-500 dark:border-slate-700"
        onDragOver={(event) => event.preventDefault()}
        onDrop={(event) => {
          event.preventDefault();
          addFiles(event.dataTransfer.files);
        }}
      >
        <span>Select or drop PDF files</span>
        <input aria-label="Select PDF files" type="file" accept={policy.allowedMimeTypes.join(",")} multiple className="sr-only" onChange={(event) => { if (event.target.files) addFiles(event.target.files); event.target.value = ""; }} />
      </label>
      {items.length > 0 && (
        <ul className="space-y-3">
          {items.map((item) => (
            <li key={item.key} className="grid gap-2 rounded-xl border border-slate-200 p-3 dark:border-slate-800 sm:grid-cols-[minmax(0,1fr)_minmax(10rem,14rem)_auto] sm:items-center">
              <span className="min-w-0 break-all text-sm">{item.file.name} <span className="text-xs text-slate-500">({formatBytes(item.file.size)})</span></span>
              <label className="grid gap-1 text-xs">Document type
                <select aria-label={`Document type for ${item.file.name}`} className="field-control" value={item.documentTypeCode} onChange={(event) => setItems((current) => current.map((entry) => entry.key === item.key ? { ...entry, documentTypeCode: event.target.value } : entry))}>
                  <option value="">Choose type</option>{documentTypes.map((type) => <option key={type.code} value={type.code}>{type.label}</option>)}
                </select>
              </label>
              <Button size="sm" variant="ghost" type="button" onClick={() => setItems((current) => current.filter((entry) => entry.key !== item.key))}>Remove</Button>
            </li>
          ))}
        </ul>
      )}
      <label className="grid max-w-md gap-1 text-xs font-medium">Optional document group
        <select aria-label="Upload document group" className="field-control" value={groupId} onChange={(event) => setGroupId(event.target.value)}>
          <option value="">No group</option>{groups.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}
        </select>
      </label>
      {validation && <Notice>{validation}</Notice>}
      {submitError !== null && <ErrorNotice error={submitError} />}
      <Button
        type="button"
        disabled={mutation.isPending || Boolean(validation)}
        onClick={() => {
          if (validation) {
            return;
          }
          setSubmitError(null);
          mutation.mutate({ items, groupId });
        }}
      >
        {mutation.isPending ? "Submitting…" : "Upload selected files"}
      </Button>
      {mutation.isSuccess && <p role="status" className="text-sm text-emerald-700 dark:text-emerald-300">Server returned outcomes for {mutation.data.length} file(s).</p>}
    </section>
  );
}

function GroupsPanel({
  gateway,
  context,
  canManage,
  documents,
}: {
  gateway: DocumentManagementApi;
  context: WorkspaceContext;
  canManage: boolean;
  documents: DocumentListItem[];
}) {
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<DocumentGroup | null>(null);
  const [name, setName] = useState("");
  const [creating, setCreating] = useState(false);
  const [memberDocument, setMemberDocument] = useState("");
  const [expandedGroupId, setExpandedGroupId] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const queryKey = [...scopeKey(context), "groups"] as const;
  const groupsQuery = useQuery({
    queryKey,
    queryFn: ({ signal }) => gateway.listGroups(context.tenantId, signal),
  });
  const groupDetailQuery = useQuery({
    queryKey: [...queryKey, "detail", expandedGroupId],
    queryFn: ({ signal }) => gateway.getGroup(context.tenantId, expandedGroupId!, signal),
    enabled: expandedGroupId !== null,
  });
  const saveMutation = useMutation({
    mutationFn: () => gateway.saveGroup(context.tenantId, {
      name: name.trim(),
      ...(editing ? { groupId: editing.groupId, rowVersion: editing.rowVersion } : {}),
    }),
    onSuccess: async () => {
      setEditing(null);
      setName("");
      setError(null);
      await queryClient.invalidateQueries({ queryKey });
    },
    onError: async (reason) => {
      setError(reason);
      if (toApiRequestError(reason).status === 409) {
        setEditing(null);
        setName("");
        await queryClient.invalidateQueries({ queryKey });
      }
    },
  });
  const membershipMutation = useMutation({
    mutationFn: ({ groupId, documentId, member }: { groupId: string; documentId: string; member: boolean }) =>
      gateway.setGroupMembership(context.tenantId, groupId, documentId, member),
    onSuccess: async () => {
      setError(null);
      await queryClient.invalidateQueries({ queryKey });
    },
    onError: async (reason) => {
      setError(reason);
      if (toApiRequestError(reason).status === 409) await queryClient.invalidateQueries({ queryKey });
    },
  });

  return (
    <section className="space-y-4 rounded-2xl border border-slate-200 bg-white p-5 dark:border-slate-800 dark:bg-slate-900">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div><h2 className="font-semibold">Document groups</h2><p className="mt-1 text-xs text-slate-500">Groups organize documents; they are not processing batches.</p></div>
        {canManage && <Button size="sm" onClick={() => { setEditing(null); setName(""); setCreating(true); }}><Plus className="size-4" />New group</Button>}
      </div>
      {groupsQuery.isPending ? <p role="status" className="text-sm text-slate-500">Loading groups…</p>
        : groupsQuery.isError ? <div className="space-y-3"><ErrorNotice error={groupsQuery.error} /><Button variant="secondary" onClick={() => void groupsQuery.refetch()}>Retry</Button></div>
          : !groupsQuery.data?.length ? <p className="text-sm text-slate-500">No groups were returned.</p>
            : <ul className="space-y-3">{groupsQuery.data.map((group) => (
              <li key={group.groupId} className="rounded-xl border border-slate-200 p-4 dark:border-slate-800">
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div><h3 className="font-semibold">{group.name}</h3><p className="mt-1 text-xs text-slate-500">{group.documentIds.length} member(s) · updated {formatDate(group.updatedAtUtc)}</p></div>
                  <div className="flex flex-wrap gap-2">
                    <Button size="sm" variant="secondary" onClick={() => setExpandedGroupId((current) => current === group.groupId ? null : group.groupId)}>
                      {expandedGroupId === group.groupId ? "Hide group details" : "View group details"}
                    </Button>
                    {canManage && <Button size="sm" variant="secondary" onClick={() => { setEditing(group); setName(group.name); setCreating(false); }}>Edit group</Button>}
                  </div>
                </div>
                {expandedGroupId === group.groupId && (
                  <div className="mt-3 border-t border-slate-100 pt-3 text-sm dark:border-slate-800">
                    {groupDetailQuery.isPending ? <p role="status">Loading group details…</p>
                      : groupDetailQuery.isError ? <div className="space-y-2"><ErrorNotice error={groupDetailQuery.error} /><Button size="sm" variant="secondary" onClick={() => void groupDetailQuery.refetch()}>Retry</Button></div>
                        : <ul className="space-y-1">{(groupDetailQuery.data?.documents ?? []).map((document) => <li key={document.documentId}>{document.fileName}</li>)}</ul>}
                  </div>
                )}
                {canManage && documents.length > 0 && (
                  <div className="mt-3 flex flex-wrap gap-2">
                    <label className="sr-only" htmlFor={`group-document-${group.groupId}`}>Document membership</label>
                    <select id={`group-document-${group.groupId}`} aria-label={`Document membership for ${group.name}`} className="field-control min-w-48" value={memberDocument} onChange={(event) => setMemberDocument(event.target.value)}>
                      <option value="">Select document</option>{documents.map((document) => <option key={document.documentId} value={document.documentId}>{document.fileName}</option>)}
                    </select>
                    <Button size="sm" variant="secondary" disabled={!memberDocument || membershipMutation.isPending} onClick={() => membershipMutation.mutate({ groupId: group.groupId, documentId: memberDocument, member: !group.documentIds.includes(memberDocument) })}>
                      {group.documentIds.includes(memberDocument) ? "Remove membership" : "Add membership"}
                    </Button>
                  </div>
                )}
              </li>
            ))}</ul>}
      {error !== null && <div className="space-y-2"><ErrorNotice error={error} />{toApiRequestError(error).status === 409 && <p role="status" className="text-xs text-slate-500">The latest server group data was refreshed. Reopen the group before retrying.</p>}</div>}
      {editing !== null || creating ? (
        <form className="grid gap-3 rounded-xl bg-slate-50 p-4 dark:bg-slate-950 sm:grid-cols-[1fr_auto_auto]" onSubmit={(event) => { event.preventDefault(); if (name.trim()) saveMutation.mutate(); }}>
          <label className="grid gap-1 text-xs font-medium">Group name<TextInput value={name} onChange={(event) => setName(event.target.value)} required maxLength={120} /></label>
          <Button type="submit" size="sm" disabled={!name.trim() || saveMutation.isPending}>{saveMutation.isPending ? "Saving…" : "Save group"}</Button>
          <Button type="button" size="sm" variant="secondary" onClick={() => { setEditing(null); setName(""); setCreating(false); }}>Cancel</Button>
        </form>
      ) : null}
    </section>
  );
}

function UploadOutcomes({ outcomes }: { outcomes: DocumentUploadOutcome[] }) {
  if (!outcomes.length) {
    return <p className="rounded-xl border border-slate-200 bg-white p-5 text-sm text-slate-500 dark:border-slate-800 dark:bg-slate-900">No uploads have been submitted in this session. Persisted upload history is not available from the Platform API.</p>;
  }
  return (
    <section className="rounded-2xl border border-slate-200 bg-white p-5 dark:border-slate-800 dark:bg-slate-900">
      <h2 className="font-semibold">Current-session upload outcomes</h2>
      <ul className="mt-4 space-y-2">{outcomes.map((item, index) => <li key={`${item.fileName}-${index}`} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-100 p-3 text-sm dark:border-slate-800">
        <span className="break-all font-medium">{item.fileName}</span><StatusBadge value={item.outcome} />{item.message && <p className="w-full text-xs text-slate-500">{item.message}</p>}
      </li>)}</ul>
      <p className="mt-3 text-xs text-slate-500">These are outcomes returned in this page session, not persisted history.</p>
    </section>
  );
}

export function DocumentManagementWorkspace({
  gateway,
  context,
  onOutcomes,
}: {
  gateway: DocumentManagementApi;
  context: WorkspaceContext;
  onOutcomes?: (outcomes: DocumentUploadOutcome[]) => void;
}) {
  const queryClient = useQueryClient();
  const [activeTab, setActiveTab] = useState<WorkspaceTab>("documents");
  const [selectedDocument, setSelectedDocument] = useState<DocumentListItem | null>(null);
  const [outcomes, setOutcomes] = useState<DocumentUploadOutcome[]>([]);
  const [uploadOpen, setUploadOpen] = useState(false);
  const [uploadItems, setUploadItems] = useState<UploadItem[]>([]);
  const [uploadGroupId, setUploadGroupId] = useState("");
  const uploadIdempotencyKeys = useRef(new Map<string, string>());
  const previousScope = useRef<WorkspaceContext | null>(null);

  useEffect(() => {
    const prior = previousScope.current;
    if (prior && (prior.actorId !== context.actorId || prior.tenantId !== context.tenantId)) {
      queryClient.removeQueries({ queryKey: scopeKey(prior) });
      setSelectedDocument(null);
      setOutcomes([]);
      setUploadOpen(false);
      setUploadItems([]);
      setUploadGroupId("");
      uploadIdempotencyKeys.current.clear();
    }
    previousScope.current = context;
  }, [context.actorId, context.tenantId, queryClient]);
  useEffect(() => () => {
    queryClient.removeQueries({ queryKey: scopeKey(context) });
  }, [context.actorId, context.tenantId, queryClient]);

  const capabilityQuery = useQuery({
    queryKey: [...scopeKey(context), "capabilities"],
    queryFn: ({ signal }) => gateway.getCapabilities(context.tenantId, signal),
    enabled: gateway.availability.state === "available",
    retry: false,
  });
  const capabilities = capabilityQuery.data;
  const typeQuery = useQuery({
    queryKey: [...scopeKey(context), "types"],
    queryFn: ({ signal }) => gateway.getDocumentTypes(context.tenantId, signal),
    enabled: capabilities?.canReadDocuments === true || capabilities?.canUploadDocuments === true,
  });
  const policyQuery = useQuery({
    queryKey: [...scopeKey(context), "upload-policy"],
    queryFn: ({ signal }) => gateway.getUploadPolicy(context.tenantId, signal),
    enabled: capabilities?.canUploadDocuments === true,
  });
  const groupsQuery = useQuery({
    queryKey: [...scopeKey(context), "groups"],
    queryFn: ({ signal }) => gateway.listGroups(context.tenantId, signal),
    enabled: capabilities?.canReadDocuments === true || capabilities?.canUploadDocuments === true,
  });
  const documentsQuery = useQuery({
    queryKey: [...scopeKey(context), "list", { pageNumber: 1, pageSize }],
    queryFn: ({ signal }) => gateway.listDocuments(context.tenantId, { pageNumber: 1, pageSize }, signal),
    enabled: capabilities?.canReadDocuments === true && activeTab === "groups",
  });

  const recordOutcomes = useCallback((result: DocumentUploadOutcome[]) => {
    setOutcomes((current) => [...result, ...current]);
    setUploadItems([]);
    setUploadGroupId("");
    setActiveTab("uploads");
    setUploadOpen(false);
    onOutcomes?.(result);
  }, [onOutcomes]);

  return (
    <div>
      <div className="mb-4 border-b border-slate-200 dark:border-slate-800">
        <div role="tablist" aria-label="Document workspace" className="flex flex-wrap gap-1">
          {tabs.map(({ id, label, icon: Icon }) => (
            <button
              key={id}
              id={`documents-workspace-tab-${id}`}
              type="button"
              role="tab"
              aria-selected={activeTab === id}
              aria-controls="documents-workspace-panel"
              tabIndex={activeTab === id ? 0 : -1}
              onKeyDown={(event) => {
                const index = tabs.findIndex((tab) => tab.id === id);
                const next = event.key === "ArrowRight" ? (index + 1) % tabs.length
                  : event.key === "ArrowLeft" ? (index - 1 + tabs.length) % tabs.length
                    : event.key === "Home" ? 0 : event.key === "End" ? tabs.length - 1 : index;
                if (next === index) return;
                event.preventDefault();
                const nextTab = tabs[next];
                if (nextTab) {
                  setActiveTab(nextTab.id);
                  document.getElementById(`documents-workspace-tab-${nextTab.id}`)?.focus();
                }
              }}
              onClick={() => setActiveTab(id)}
              className={`inline-flex min-h-11 items-center gap-2 border-b-2 px-3 text-sm font-medium focus-visible:outline focus-visible:outline-2 focus-visible:outline-brand-600 ${activeTab === id ? "border-brand-600 text-brand-700 dark:text-blue-300" : "border-transparent text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-white"}`}
            >
              <Icon aria-hidden="true" className="size-4" />{label}
            </button>
          ))}
        </div>
      </div>
      <section id="documents-workspace-panel" role="tabpanel" aria-labelledby={`documents-workspace-tab-${activeTab}`} tabIndex={0}>
      {gateway.availability.state !== "available" ? (
        activeTab === "documents" ? (
          <div className="space-y-4">
            <div className="flex justify-end"><Button disabled title="A published tenant upload policy and Platform intake gateway are required."><Upload className="size-4" />Upload PDFs</Button></div>
            <div className="grid gap-3 rounded-2xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900 sm:grid-cols-3">
              <TextInput aria-label="Search documents" placeholder="Search documents" disabled />
              <select aria-label="Filter by document type" className="field-control" disabled><option>All document types</option></select>
              <select aria-label="Filter by review status" className="field-control" disabled><option>All review statuses</option></select>
              <div className="sm:col-span-3"><Notice kind="info">This authenticated workspace is unavailable until the Platform publishes the tenant-scoped gateway and effective capabilities. No document requests are sent. Missing operations: {gateway.availability.missingOperations.join(", ")}.</Notice></div>
            </div>
          </div>
        ) : activeTab === "groups" ? (
          <Notice kind="info">Document groups are unavailable until tenant-scoped Platform group and membership operations are published.</Notice>
        ) : (
          <p className="rounded-2xl border border-slate-200 bg-white p-5 text-sm text-slate-500 dark:border-slate-800 dark:bg-slate-900">No uploads have been submitted in this session. Persisted upload history is not available from the Platform API.</p>
        )
      ) : capabilityQuery.isPending ? (
        <p role="status" className="p-5 text-sm text-slate-500">Verifying document capabilities…</p>
      ) : capabilityQuery.isError || !capabilities ? (
        <div className="space-y-3"><ErrorNotice error={capabilityQuery.error ?? new DocumentManagementUnavailableError("tenant-capabilities")} /><p className="text-sm text-slate-500">Document access is denied until capabilities can be verified.</p><Button variant="secondary" onClick={() => void capabilityQuery.refetch()}>Retry capability check</Button></div>
      ) : !capabilities.canReadDocuments && !capabilities.canUploadDocuments ? (
        <Notice>You do not have a verified document capability in this tenant.</Notice>
      ) : selectedDocument ? (
        <DocumentDetail
          gateway={gateway}
          context={context}
          document={selectedDocument}
          capabilities={capabilities}
          documentTypes={typeQuery.data ?? []}
          uploadPolicy={policyQuery.data}
          onBack={() => setSelectedDocument(null)}
        />
      ) : (
        <>
          {activeTab === "documents" && (
            <>
              {capabilities.canUploadDocuments && (
                <div className="mb-4 flex justify-end"><Button disabled={!policyQuery.data || typeQuery.isError || policyQuery.isError} onClick={() => setUploadOpen(true)}><Upload className="size-4" />Upload PDFs</Button></div>
              )}
              {typeQuery.isError && <div className="mb-4"><ErrorNotice error={typeQuery.error} /></div>}
              <DocumentsList
                gateway={gateway}
                context={context}
                capabilities={capabilities}
                documentTypes={typeQuery.data ?? []}
                onSelect={setSelectedDocument}
              />
              <Dialog open={uploadOpen} onOpenChange={setUploadOpen} title="Upload PDF documents" description="Intake creates pending-review versions only; it does not start processing.">
                {policyQuery.isError ? <ErrorNotice error={policyQuery.error} /> : policyQuery.data && (
                  <UploadPanel
                    gateway={gateway}
                    context={context}
                    capabilities={capabilities}
                    documentTypes={typeQuery.data ?? []}
                    policy={policyQuery.data}
                    groups={groupsQuery.data ?? []}
                    items={uploadItems}
                    setItems={setUploadItems}
                    groupId={uploadGroupId}
                    setGroupId={setUploadGroupId}
                    idempotencyKeys={uploadIdempotencyKeys}
                    onOutcomes={recordOutcomes}
                  />
                )}
              </Dialog>
            </>
          )}
          {activeTab === "groups" && (
            <GroupsPanel
              gateway={gateway}
              context={context}
              canManage={capabilities.canManageGroups}
              documents={documentsQuery.data?.items ?? []}
            />
          )}
          {activeTab === "uploads" && <UploadOutcomes outcomes={outcomes} />}
        </>
      )}
      </section>
    </div>
  );
}

export function DocumentsPage() {
  const { profile, status } = useAuth();
  const gateway = unavailableDocumentManagementApi;
  const queryClient = useQueryClient();
  const [selectedTenant, setSelectedTenant] = useState<{ actorId: string; tenantId: string } | null>(null);
  const previousActorId = useRef<string | null>(null);
  const actorId = profile?.userId === undefined ? "" : String(profile.userId);
  const tenantsQuery = useQuery({
    queryKey: ["documents", "tenant-memberships", actorId || "unknown"],
    queryFn: ({ signal }) => getMyTenants(signal),
    enabled: status === "signedIn" && profile !== null,
  });
  useEffect(() => {
    const previousActor = previousActorId.current;
    if (previousActor && (previousActor !== actorId || status !== "signedIn")) {
      queryClient.removeQueries({ queryKey: ["documents", "tenant-memberships", previousActor] });
      setSelectedTenant(null);
    }
    previousActorId.current = status === "signedIn" && actorId ? actorId : null;
  }, [actorId, queryClient, status]);
  const serverTenants = tenantsQuery.data ?? [];
  const selectedTenantId = selectedTenant?.actorId === actorId ? selectedTenant.tenantId : "";
  const serverSelectedTenant = serverTenants.find((tenant) => String(tenant.tenantId) === selectedTenantId);
  const context = status === "signedIn" && actorId && serverSelectedTenant?.tenantId !== undefined
    ? { actorId, tenantId: String(serverSelectedTenant.tenantId) }
    : undefined;

  return (
    <div>
      <PageHeading
        eyebrow="Tenant workspace"
        title="Documents"
        description="Secure document intake, organization, version review, and private preview."
        action={<Button type="button" variant="secondary" disabled title="Manual Run requires an approved Platform contract and durable Core job implementation.">Manual Run <ArrowUpRight aria-hidden="true" className="size-4" /></Button>}
      />
      {tenantsQuery.isPending ? (
        <p role="status" className="mb-5 text-sm text-slate-500">Loading your authorized tenant contexts…</p>
      ) : tenantsQuery.isError ? (
        <div className="mb-5 space-y-3"><ErrorNotice error={tenantsQuery.error} /><Button variant="secondary" onClick={() => void tenantsQuery.refetch()}>Retry tenant lookup</Button></div>
      ) : (
        <div className="mb-5 max-w-lg">
          <Field label="Tenant context" htmlFor="documents-tenant">
            <select
              id="documents-tenant"
              className="field-control"
              value={selectedTenantId}
              onChange={(event) => setSelectedTenant({ actorId, tenantId: event.target.value })}
            >
              <option value="">Select a tenant from your server-provided memberships</option>
              {serverTenants.map((tenant: TenantSummary) => tenant.tenantId === undefined ? null : (
                <option key={tenant.tenantId} value={String(tenant.tenantId)}>{tenant.displayName ?? "Unnamed tenant"} · {tenant.tenantTypeCode ?? "Type unavailable"}</option>
              ))}
            </select>
          </Field>
        </div>
      )}

      {context && status === "signedIn" ? (
        <DocumentManagementWorkspace
          key={`${context.actorId}:${context.tenantId}`}
          gateway={gateway}
          context={context}
        />
      ) : (
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="flex items-start gap-3 rounded-xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900">
            <LockKeyhole aria-hidden="true" className="mt-0.5 size-4 shrink-0 text-brand-600" />
            <div><h2 className="text-sm font-semibold">Tenant context not selected</h2><p className="mt-1 text-xs text-slate-500 dark:text-slate-400">Choose a tenant returned by the authenticated Platform API. Capabilities still must be verified before access.</p></div>
          </div>
          <div className="rounded-xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900">
            <h2 className="text-sm font-semibold">Run is unavailable</h2>
            <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">Upload and review never start processing. No Run request or job polling is implemented.</p>
          </div>
        </div>
      )}
    </div>
  );
}
