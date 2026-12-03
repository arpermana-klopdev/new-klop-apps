import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../src/api/client";
import { DocumentsPage } from "../src/features/documents/DocumentsPage";
import {
  DocumentManagementUnavailableError,
  documentManagementOperations,
  unavailableDocumentManagementApi,
} from "../src/features/documents/api";

describe("DocumentsPage", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  beforeEach(() => {
    vi.spyOn(api, "request").mockResolvedValue({ data: {} });
  });

  it("fails closed without publishing records, upload, or processing actions", () => {
    render(<DocumentsPage />);

    expect(screen.getByRole("heading", { name: "Documents" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Document records are unavailable" })).toBeInTheDocument();
    expect(screen.getByText("Tenant context not selected")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Upload PDFs/ })).toBeDisabled();
    expect(screen.getByRole("button", { name: /Manual Run/ })).toBeDisabled();
    expect(screen.getByRole("textbox", { name: "Search documents" })).toBeDisabled();
    expect(api.request).not.toHaveBeenCalled();
  });

  it("switches accessible workspace tabs and avoids claiming persisted upload history", () => {
    render(<DocumentsPage />);

    fireEvent.click(screen.getByRole("tab", { name: "Document Groups" }));
    expect(screen.getByRole("tabpanel")).toHaveAttribute("aria-labelledby", "documents-tab-groups");
    expect(screen.getByText(/Group listing, editing, and membership changes require tenant-scoped Platform gateway operations/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("tab", { name: "Upload History" }));
    expect(screen.getByRole("heading", { name: "Upload outcomes" })).toBeInTheDocument();
    expect(screen.getByText(/Persisted upload history is not available/)).toBeInTheDocument();
    expect(screen.getByText(/no uploads have been submitted in this session/)).toBeInTheDocument();
  });

  it("supports arrow-key navigation between workspace tabs", () => {
    render(<DocumentsPage />);
    const allDocumentsTab = screen.getByRole("tab", { name: "All Documents" });

    allDocumentsTab.focus();
    fireEvent.keyDown(allDocumentsTab, { key: "ArrowRight" });

    expect(screen.getByRole("tab", { name: "Document Groups" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("tab", { name: "Document Groups" })).toHaveFocus();
  });

  it("keeps every production adapter operation explicitly unavailable without making HTTP calls", async () => {
    const file = new File(["test"], "sample.pdf", { type: "application/pdf" });
    const calls = [
      () => unavailableDocumentManagementApi.getCapabilities("tenant"),
      () => unavailableDocumentManagementApi.getDocumentTypes("tenant"),
      () => unavailableDocumentManagementApi.listDocuments("tenant"),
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
    await expect(unavailableDocumentManagementApi.listDocuments("tenant"))
      .rejects.toMatchObject({ status: 503, code: "PLATFORM_DOCUMENT_GATEWAY_UNAVAILABLE" });
    for (const call of calls) {
      await expect(call()).rejects.toBeInstanceOf(DocumentManagementUnavailableError);
    }
    expect(api.request).not.toHaveBeenCalled();
  });
});
