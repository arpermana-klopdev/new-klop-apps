import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api, ApiRequestError } from "../src/api/client";
import { DocumentsPage, DocumentManagementWorkspace } from "../src/features/documents/DocumentsPage";
import {
  DocumentManagementUnavailableError,
  documentManagementOperations,
  unavailableDocumentManagementApi,
  type DocumentManagementApi,
  type DocumentUploadRequest,
} from "../src/features/documents/api";

vi.mock("../src/app/AuthContext", () => ({
  useAuth: () => ({ status: "signedIn", profile: { userId: 7 }, error: null }),
}));

vi.mock("../src/features/auth/TermsPdfViewer", () => ({
  TermsPdfViewer: ({ documentUrl, documentTitle }: { documentUrl: string; documentTitle: string }) => (
    <div data-testid="private-pdf-viewer">{documentTitle}:{documentUrl}</div>
  ),
}));

const documentRecord = {
  documentId: "doc-1",
  documentTypeCode: "type-invoice",
  fileName: "synthetic-invoice.pdf",
  groupIds: ["group-1"],
  latestVersion: 2,
  latestReviewStatus: "PENDING_REVIEW" as const,
  createdAtUtc: "2026-12-01T10:00:00Z",
  updatedAtUtc: "2026-12-02T10:00:00Z",
};
const versions = [
  {
    documentVersionId: "version-2",
    versionNumber: 2,
    fileName: "synthetic-invoice.pdf",
    reviewStatus: "PENDING_REVIEW" as const,
    createdAtUtc: "2026-12-02T10:00:00Z",
  },
  {
    documentVersionId: "version-1",
    versionNumber: 1,
    fileName: "synthetic-invoice.pdf",
    reviewStatus: "REJECTED" as const,
    createdAtUtc: "2026-12-01T10:00:00Z",
  },
];
const syntheticGroup = {
  groupId: "group-1",
  name: "Synthetic group",
  documentIds: ["doc-1"],
  updatedAtUtc: "2026-12-02T10:00:00Z",
  rowVersion: "row-1",
};

function createGateway(overrides: Partial<DocumentManagementApi> = {}) {
  return {
    availability: { state: "available", missingOperations: [] } as const,
    getCapabilities: vi.fn().mockResolvedValue({
      canReadDocuments: true,
      canUploadDocuments: true,
      canManageGroups: true,
      canReviewVersions: true,
    }),
    getDocumentTypes: vi.fn().mockResolvedValue([{ code: "type-invoice", label: "Synthetic invoice" }]),
    listDocuments: vi.fn().mockResolvedValue({
      items: [documentRecord],
      pageNumber: 1,
      pageSize: 10,
      totalCount: 1,
    }),
    getDocument: vi.fn().mockResolvedValue({
      document: documentRecord,
      versions,
      reviewHistory: [{
        reviewDecisionId: "review-1",
        documentVersionId: "version-1",
        decision: "REJECT",
        reason: "Synthetic prior decision",
        decidedAtUtc: "2026-12-01T12:00:00Z",
      }],
    }),
    getGroup: vi.fn().mockResolvedValue({ ...syntheticGroup, documents: [documentRecord] }),
    getUploadPolicy: vi.fn().mockResolvedValue({
      allowedMimeTypes: ["application/pdf"],
      maxFileCount: 2,
      maxFileBytes: 1024,
      maxTotalBytes: 1500,
    }),
    uploadDocuments: vi.fn().mockResolvedValue([{
      fileName: "new-synthetic.pdf",
      outcome: "PARTIAL",
      documentId: "doc-2",
      documentVersionId: "version-new",
      message: "Synthetic partial outcome",
    }]),
    listGroups: vi.fn().mockResolvedValue([syntheticGroup]),
    saveGroup: vi.fn().mockImplementation(async (_tenantId, group) => ({
      ...syntheticGroup,
      ...group,
      groupId: group.groupId ?? "group-new",
      rowVersion: "row-2",
    })),
    setGroupMembership: vi.fn().mockResolvedValue(undefined),
    uploadVersion: vi.fn().mockResolvedValue(versions[0]),
    getPrivateVersionPdf: vi.fn().mockResolvedValue(new Blob(["synthetic"], { type: "application/pdf" })),
    decideReview: vi.fn().mockResolvedValue({
      reviewDecisionId: "review-new",
      documentVersionId: "version-2",
      decision: "APPROVE",
      reason: "Synthetic approval",
      decidedAtUtc: "2026-12-03T10:00:00Z",
    }),
    ...overrides,
  } satisfies DocumentManagementApi;
}

function renderWorkspace(gateway: DocumentManagementApi, tenantId = "tenant-11") {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  const rendered = render(
    <QueryClientProvider client={queryClient}>
      <DocumentManagementWorkspace
        gateway={gateway}
        context={{ actorId: "actor-7", tenantId }}
      />
    </QueryClientProvider>,
  );
  return { ...rendered, queryClient };
}

describe("DocumentsPage", () => {
  beforeEach(() => {
    vi.spyOn(api, "request").mockResolvedValue({ data: {} });
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("fails closed in production without a published gateway or document calls", async () => {
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <DocumentsPage workspaceContext={{ actorId: "actor-7", tenantId: "tenant-11" }} />
      </QueryClientProvider>,
    );

    expect(await screen.findByText(/No document requests are sent/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Upload PDFs/ })).toBeDisabled();
    expect(screen.getByRole("button", { name: /Manual Run/ })).toBeDisabled();
    expect(screen.getByRole("textbox", { name: "Search documents" })).toBeDisabled();
    expect(screen.getByRole("tab", { name: "All Documents" })).toHaveAttribute("aria-selected", "true");
    expect(api.request).not.toHaveBeenCalled();
  });

  it("shows group and current-session upload states without claiming persisted history", async () => {
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <DocumentsPage workspaceContext={{ actorId: "actor-7", tenantId: "tenant-11" }} />
      </QueryClientProvider>,
    );

    await screen.findByText(/No document requests are sent/);
    await userEvent.click(screen.getByRole("tab", { name: "Document Groups" }));
    expect(screen.getByText(/group and membership operations are published/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("tab", { name: "Upload History" }));
    expect(screen.getByText(/No uploads have been submitted in this session/)).toBeInTheDocument();
    expect(screen.getByText(/Persisted upload history is not available/)).toBeInTheDocument();
  });

  it("supports arrow-key navigation between accessible workspace tabs", async () => {
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <DocumentsPage workspaceContext={{ actorId: "actor-7", tenantId: "tenant-11" }} />
      </QueryClientProvider>,
    );
    await screen.findByText(/No document requests are sent/);
    const allDocumentsTab = screen.getByRole("tab", { name: "All Documents" });
    allDocumentsTab.focus();
    fireEvent.keyDown(allDocumentsTab, { key: "ArrowRight" });
    expect(screen.getByRole("tab", { name: "Document Groups" })).toHaveFocus();
  });

  it("keeps every default adapter operation unavailable with no HTTP requests", async () => {
    const file = new File(["synthetic"], "synthetic.pdf", { type: "application/pdf" });
    const calls = [
      () => unavailableDocumentManagementApi.getCapabilities("tenant"),
      () => unavailableDocumentManagementApi.getDocumentTypes("tenant"),
      () => unavailableDocumentManagementApi.listDocuments("tenant", { pageNumber: 1, pageSize: 10 }),
      () => unavailableDocumentManagementApi.getDocument("tenant", "document"),
      () => unavailableDocumentManagementApi.getGroup("tenant", "group"),
      () => unavailableDocumentManagementApi.getUploadPolicy("tenant"),
      () => unavailableDocumentManagementApi.uploadDocuments("tenant", {
        files: [file],
        documentTypeCodes: ["type"],
        idempotencyKey: "test-key",
      }),
      () => unavailableDocumentManagementApi.listGroups("tenant"),
      () => unavailableDocumentManagementApi.saveGroup("tenant", { name: "test" }),
      () => unavailableDocumentManagementApi.setGroupMembership("tenant", "group", "document", true),
      () => unavailableDocumentManagementApi.uploadVersion("tenant", "document", file, "test-key"),
      () => unavailableDocumentManagementApi.getPrivateVersionPdf("tenant", "version"),
      () => unavailableDocumentManagementApi.decideReview("tenant", "version", "APPROVE", "reason"),
    ];
    expect(documentManagementOperations).toHaveLength(8);
    await expect(unavailableDocumentManagementApi.listDocuments("tenant", { pageNumber: 1, pageSize: 10 }))
      .rejects.toMatchObject({ status: 503, code: "PLATFORM_DOCUMENT_GATEWAY_UNAVAILABLE" });
    for (const call of calls) await expect(call()).rejects.toBeInstanceOf(DocumentManagementUnavailableError);
    expect(api.request).not.toHaveBeenCalled();
  });

  it("lists actual adapter records and sends server paging and filter selections", async () => {
    const gateway = createGateway();
    renderWorkspace(gateway);
    expect((await screen.findAllByText("synthetic-invoice.pdf")).length).toBeGreaterThan(0);

    await userEvent.selectOptions(screen.getByLabelText("Document type"), "type-invoice");
    await waitFor(() => expect(gateway.listDocuments).toHaveBeenLastCalledWith(
      "tenant-11",
      expect.objectContaining({ documentTypeCode: "type-invoice", pageNumber: 1, pageSize: 10 }),
      expect.any(AbortSignal),
    ));
    expect(screen.getByText("Page 1 of 1 · 1 documents")).toBeInTheDocument();
  });

  it("validates published policy and reuses an idempotency key for an exact retry", async () => {
    const requests: DocumentUploadRequest[] = [];
    const uploadDocuments = vi.fn(async (_tenantId: string, request: DocumentUploadRequest) => {
      requests.push(request);
      if (requests.length === 1) throw new ApiRequestError("UNAVAILABLE", "Try again", 503);
      return [{ fileName: "new-synthetic.pdf", outcome: "DUPLICATE" as const }];
    });
    const gateway = createGateway({ uploadDocuments });
    renderWorkspace(gateway);
    await screen.findAllByText("synthetic-invoice.pdf");
    await userEvent.click(screen.getByRole("button", { name: "Upload PDFs" }));
    const file = new File(["fixture-pdf"], "new-synthetic.pdf", { type: "application/pdf", lastModified: 1 });
    await userEvent.upload(screen.getByLabelText("Select PDF files"), file);
    await userEvent.selectOptions(screen.getByLabelText("Document type for new-synthetic.pdf"), "type-invoice");
    const submit = screen.getByRole("button", { name: "Upload selected files" });
    await userEvent.click(submit);
    expect(await screen.findByText("Try again")).toBeInTheDocument();
    await userEvent.click(submit);
    await screen.findByText(/Server returned outcomes for 1 file/);
    expect(requests).toHaveLength(2);
    expect(requests[0]?.idempotencyKey).toBe(requests[1]?.idempotencyKey);
    expect(requests[0]?.documentTypeCodes).toEqual(["type-invoice"]);
  });

  it("recovers from stale group edits and applies membership only through the adapter", async () => {
    const saveGroup = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError("CONFLICT", "Refresh group", 409))
      .mockResolvedValueOnce({ ...syntheticGroup, name: "Renamed group", rowVersion: "row-3" });
    const gateway = createGateway({ saveGroup });
    renderWorkspace(gateway);
    await screen.findAllByText("synthetic-invoice.pdf");
    await userEvent.click(screen.getByRole("tab", { name: "Document Groups" }));
    await screen.findByText("Synthetic group");
    await userEvent.click(screen.getByRole("button", { name: "Edit group" }));
    const groupName = screen.getByRole("textbox", { name: "Group name" });
    await userEvent.clear(groupName);
    await userEvent.type(groupName, "Renamed group");
    await userEvent.click(screen.getByRole("button", { name: "Save group" }));
    expect(await screen.findByText(/latest server group data was refreshed/)).toBeInTheDocument();
    expect(gateway.listGroups.mock.calls.length).toBeGreaterThanOrEqual(2);

    await userEvent.click(screen.getByRole("button", { name: "Edit group" }));
    await userEvent.clear(screen.getByRole("textbox", { name: "Group name" }));
    await userEvent.type(screen.getByRole("textbox", { name: "Group name" }), "Renamed group");
    await userEvent.click(screen.getByRole("button", { name: "Save group" }));
    await waitFor(() => expect(saveGroup).toHaveBeenCalledTimes(2));
    expect(saveGroup).toHaveBeenLastCalledWith("tenant-11", expect.objectContaining({ rowVersion: "row-1" }));

    await userEvent.selectOptions(screen.getByLabelText("Document membership for Synthetic group"), "doc-1");
    await userEvent.click(screen.getByRole("button", { name: "Remove membership" }));
    await waitFor(() => expect(gateway.setGroupMembership).toHaveBeenCalledWith("tenant-11", "group-1", "doc-1", false));
  });

  it("previews the selected exact version, records review by that version, and revokes blob URL", async () => {
    const createdUrls: string[] = [];
    const revokedUrls: string[] = [];
    vi.spyOn(URL, "createObjectURL").mockImplementation(() => {
      const url = `blob:synthetic-${createdUrls.length + 1}`;
      createdUrls.push(url);
      return url;
    });
    vi.spyOn(URL, "revokeObjectURL").mockImplementation((url) => revokedUrls.push(url));
    const gateway = createGateway();
    const { unmount } = renderWorkspace(gateway);
    await screen.findAllByText("synthetic-invoice.pdf");
    await userEvent.click(screen.getAllByRole("button", { name: "View details" })[0]!);
    expect(await screen.findByTestId("private-pdf-viewer")).toHaveTextContent("synthetic-invoice.pdf:blob:synthetic-1");
    expect(gateway.getPrivateVersionPdf).toHaveBeenCalledWith("tenant-11", "version-2", expect.any(AbortSignal));

    await userEvent.selectOptions(screen.getByLabelText("Exact version"), "version-1");
    await screen.findByText("synthetic-invoice.pdf:blob:synthetic-2");
    await userEvent.selectOptions(screen.getByLabelText("Exact version"), "version-2");
    await userEvent.click(screen.getByRole("button", { name: "Review this version" }));
    await userEvent.selectOptions(screen.getByLabelText("Decision"), "REJECT");
    await userEvent.type(screen.getByLabelText("Reason"), "Synthetic review reason");
    await userEvent.click(screen.getByRole("button", { name: "Confirm reject" }));
    await waitFor(() => expect(gateway.decideReview).toHaveBeenCalledWith("tenant-11", "version-2", "REJECT", "Synthetic review reason"));
    unmount();
    expect(revokedUrls).toContain("blob:synthetic-1");
    expect(revokedUrls).toContain("blob:synthetic-2");
  });

  it.each([401, 403, 404, 409, 413, 503])("denies document listing when the server returns %s", async (status) => {
    const gateway = createGateway({
      listDocuments: vi.fn().mockRejectedValue(new ApiRequestError(`HTTP_${status}`, `Synthetic HTTP ${status}`, status)),
    });
    renderWorkspace(gateway);
    expect(await screen.findByText(`Synthetic HTTP ${status}`)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "View details" })).not.toBeInTheDocument();
  });

  it("denies all document queries when capability discovery fails", async () => {
    const gateway = createGateway({
      getCapabilities: vi.fn().mockRejectedValue(new ApiRequestError("FORBIDDEN", "Synthetic forbidden", 403)),
    });
    renderWorkspace(gateway);
    expect(await screen.findByText("Document access is denied until capabilities can be verified.")).toBeInTheDocument();
    expect(gateway.listDocuments).not.toHaveBeenCalled();
    expect(gateway.getUploadPolicy).not.toHaveBeenCalled();
  });

  it("isolates adapter requests by server-selected tenant and cancels in-flight private preview on scope change", async () => {
    let resolvePdf: ((blob: Blob) => void) | undefined;
    let previewSignal: AbortSignal | undefined;
    const gateway = createGateway({
      getPrivateVersionPdf: vi.fn((_tenantId: string, _versionId: string, signal?: AbortSignal): Promise<Blob> => {
        previewSignal = signal;
        return new Promise<Blob>((resolve) => { resolvePdf = resolve; });
      }),
    });
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const renderScoped = (tenantId: string) => (
      <QueryClientProvider client={queryClient}>
        <DocumentManagementWorkspace gateway={gateway} context={{ actorId: "actor-7", tenantId }} />
      </QueryClientProvider>
    );
    const rendered = render(renderScoped("tenant-11"));
    await screen.findAllByText("synthetic-invoice.pdf");
    await userEvent.click(screen.getAllByRole("button", { name: "View details" })[0]!);
    await waitFor(() => expect(gateway.getPrivateVersionPdf).toHaveBeenCalledWith("tenant-11", "version-2", expect.any(AbortSignal)));
    rendered.rerender(renderScoped("tenant-22"));
    await screen.findAllByText("synthetic-invoice.pdf");
    expect(previewSignal?.aborted).toBe(true);
    expect(gateway.listDocuments).toHaveBeenLastCalledWith("tenant-22", expect.objectContaining({ pageNumber: 1 }), expect.any(AbortSignal));
    resolvePdf?.(new Blob(["late result"], { type: "application/pdf" }));
    expect(screen.queryByTestId("private-pdf-viewer")).not.toBeInTheDocument();
  });

  it("validates each file against the server-provided upload policy", async () => {
    const gateway = createGateway();
    renderWorkspace(gateway);
    await screen.findAllByText("synthetic-invoice.pdf");
    await userEvent.click(screen.getByRole("button", { name: "Upload PDFs" }));
    const tooLarge = new File(["x".repeat(1200)], "large.pdf", { type: "application/pdf" });
    await userEvent.upload(screen.getByLabelText("Select PDF files"), tooLarge);
    await userEvent.selectOptions(screen.getByLabelText("Document type for large.pdf"), "type-invoice");
    expect(screen.getByText(/Each file must be no larger than/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Upload selected files" })).toBeDisabled();
    expect(gateway.uploadDocuments).not.toHaveBeenCalled();
  });
});
