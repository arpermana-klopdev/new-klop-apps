import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiRequestError } from "../src/api/client";
import {
  getSystemConfigurationApprovals,
  getSystemConfigurationCatalog,
  getSystemConfigurationHistory,
  getSystemConfigurationPermissions,
  getSystemConfigurationRequests,
  cancelSystemConfigurationRequest,
  createSystemConfigurationDraft,
  decideSystemConfigurationRequest,
  updateSystemConfigurationDraft,
} from "../src/api/systemConfiguration";
import type { SystemConfigurationCatalogItem, SystemConfigurationRequestItem } from "../src/api/contracts";
import { SystemConfigurationPage } from "../src/features/setup/SystemConfigurationPage";

vi.mock("../src/api/systemConfiguration", () => ({
  getSystemConfigurationPermissions: vi.fn(),
  getSystemConfigurationCatalog: vi.fn(),
  getSystemConfigurationRequests: vi.fn(),
  getSystemConfigurationApprovals: vi.fn(),
  getSystemConfigurationHistory: vi.fn(),
  createSystemConfigurationDraft: vi.fn(),
  updateSystemConfigurationDraft: vi.fn(),
  submitSystemConfigurationDraft: vi.fn(),
  decideSystemConfigurationRequest: vi.fn(),
  cancelSystemConfigurationRequest: vi.fn(),
  applySystemConfigurationRequest: vi.fn(),
}));

function renderWithProviders(page: ReactNode) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return {
    ...render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>{page}</MemoryRouter>
      </QueryClientProvider>,
    ),
    queryClient,
  };
}

function requestItem(overrides: Partial<SystemConfigurationRequestItem> = {}): SystemConfigurationRequestItem {
  return {
    requestId: "00000000-0000-4000-8000-000000000001",
    configurationKey: "database.command_timeout_seconds",
    status: "SUBMITTED",
    proposedInteger: 45,
    expectedVersionNumber: 1,
    reasonCode: "CAPACITY_ADJUSTMENT",
    createdAtUtc: "2026-01-01T00:00:00Z",
    updatedAtUtc: null,
    requestConcurrencyVersion: "AQIDBAUGBwg=",
    canEdit: false,
    canSubmit: false,
    canCancel: false,
    canApprove: false,
    canReject: false,
    canApply: false,
    ...overrides,
  };
}

describe("System Configuration page", () => {
  beforeEach(() => {
    vi.mocked(getSystemConfigurationPermissions).mockReset();
    vi.mocked(getSystemConfigurationCatalog).mockReset();
    vi.mocked(getSystemConfigurationRequests).mockReset();
    vi.mocked(getSystemConfigurationApprovals).mockReset();
    vi.mocked(getSystemConfigurationHistory).mockReset();
    vi.mocked(cancelSystemConfigurationRequest).mockReset();
    vi.mocked(decideSystemConfigurationRequest).mockReset();
    vi.mocked(createSystemConfigurationDraft).mockReset();
    vi.mocked(updateSystemConfigurationDraft).mockReset();
  });

  it("fails closed when the capability endpoint denies or cannot verify access", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockRejectedValue(
      new ApiRequestError("FORBIDDEN", "denied", 403),
    );
    renderWithProviders(<SystemConfigurationPage />);

    expect(await screen.findByText(/Configuration capability could not be verified/)).toBeInTheDocument();
    expect(getSystemConfigurationCatalog).not.toHaveBeenCalled();
    expect(getSystemConfigurationRequests).not.toHaveBeenCalled();
  });

  it("shows only safe metadata and no edit controls while the candidate is held", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: true, canCreateRequest: true, canEditRequest: true, canSubmit: true,
      canCancel: true, canApprove: true, canApply: true, canReadHistory: true,
    });
    vi.mocked(getSystemConfigurationCatalog).mockResolvedValue({
      items: [{
        configurationKey: "database.command_timeout_seconds",
        category: "Database",
        valueType: "INTEGER",
        storageType: "PLAIN",
        readiness: "PRESENT",
        managementStatus: "HOLD",
        isEditable: false,
        requiresApproval: true,
        requiresRestart: true,
        versionNumber: 1,
        concurrencyVersion: "AQIDBAUGBwg=",
        createdAtUtc: "2026-01-01T00:00:00Z",
        updatedAtUtc: null,
        minimum: 1,
        maximum: 120,
      }],
      pageNumber: 1,
      pageSize: 25,
      totalCount: 1,
      unclassifiedCount: 3,
      manualSettingsMetadataPresentCount: 0,
      manualSettingsMissingCount: 0,
      manualSettingsInactiveCount: 0,
      manualSettingsInvalidCount: 0,
      manualSettingsOptionalAbsentCount: 10,
    });
    renderWithProviders(<SystemConfigurationPage />);

    const table = await screen.findByRole("table", { name: /allowlisted configuration metadata/i });
    expect(within(table).getByText("database.command_timeout_seconds")).toBeInTheDocument();
    expect(within(table).getByText("PRESENT")).toBeInTheDocument();
    expect(within(table).getByText("HOLD")).toBeInTheDocument();
    expect(within(table).queryByRole("button", { name: "Request change" })).not.toBeInTheDocument();
    expect(screen.getByText("Unclassified keys withheld: 3")).toBeInTheDocument();
    expect(screen.getByText(/Persisted SQL metadata does not represent the process’s startup-loaded runtime value/))
      .toBeInTheDocument();
  });

  it("keeps request, approval, and history views separate and paginated", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: true, canCreateRequest: false, canEditRequest: false, canSubmit: false,
      canCancel: false, canApprove: true, canApply: false, canReadHistory: true,
    });
    vi.mocked(getSystemConfigurationCatalog).mockResolvedValue({
      items: [], pageNumber: 1, pageSize: 25, totalCount: 0, unclassifiedCount: 0,
      manualSettingsMetadataPresentCount: 0, manualSettingsMissingCount: 0,
      manualSettingsInactiveCount: 0, manualSettingsInvalidCount: 0,
      manualSettingsOptionalAbsentCount: 10,
    });
    vi.mocked(getSystemConfigurationRequests).mockResolvedValue({
      items: [{
        requestId: "00000000-0000-4000-8000-000000000001",
        configurationKey: "database.command_timeout_seconds",
        status: "SUBMITTED",
        proposedInteger: 45,
        expectedVersionNumber: 1,
        reasonCode: "CAPACITY_ADJUSTMENT",
        createdAtUtc: "2026-01-01T00:00:00Z",
        updatedAtUtc: null,
        requestConcurrencyVersion: "AQIDBAUGBwg=",
        canEdit: false,
        canSubmit: false,
        canCancel: false,
        canApprove: false,
        canReject: false,
        canApply: false,
      }],
      pageNumber: 1, pageSize: 25, totalCount: 1,
    });
    vi.mocked(getSystemConfigurationApprovals).mockResolvedValue({
      items: [], pageNumber: 1, pageSize: 25, totalCount: 0,
    });
    vi.mocked(getSystemConfigurationHistory).mockResolvedValue({
      items: [], pageNumber: 1, pageSize: 25, totalCount: 0,
    });
    renderWithProviders(<SystemConfigurationPage />);

    expect(await screen.findByRole("tab", { name: "Approvals" })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Change Requests" }));
    expect(await screen.findByText("CAPACITY_ADJUSTMENT")).toBeInTheDocument();
    expect(screen.getByText("45")).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Configuration results pages" })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "History" }));
    expect(await screen.findByText("No approval decisions or applied configuration history were returned."))
      .toBeInTheDocument();
  });

  it("allows history-only access and identifies decision events without implying an applied value", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: false, canCreateRequest: false, canEditRequest: false, canSubmit: false,
      canCancel: false, canApprove: false, canApply: false, canReadHistory: true,
    });
    vi.mocked(getSystemConfigurationHistory).mockResolvedValue({
      items: [{
        historyId: -1,
        configurationKey: "database.command_timeout_seconds",
        versionNumber: 1,
        changeType: "APPROVE",
        appliedInteger: null,
        reasonCode: "ROUTINE_MAINTENANCE",
        occurredAtUtc: "2026-01-01T00:00:00Z",
        actorUserId: 12,
      }],
      pageNumber: 1, pageSize: 25, totalCount: 1,
    });

    renderWithProviders(<SystemConfigurationPage />);

    expect(await screen.findByRole("tab", { name: "History" })).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: "Catalog" })).not.toBeInTheDocument();
    expect(await screen.findByRole("table", { name: /safe approval decisions and applied history/i }))
      .toBeInTheDocument();
    expect(screen.getByText("APPROVE")).toBeInTheDocument();
    expect(screen.getByText("12")).toBeInTheDocument();
    expect(screen.getByText("—")).toBeInTheDocument();
    expect(getSystemConfigurationCatalog).not.toHaveBeenCalled();
  });

  it("offers cancellation for an approved request when the server marks it cancelable", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: true, canCreateRequest: false, canEditRequest: false, canSubmit: false,
      canCancel: true, canApprove: false, canApply: false, canReadHistory: false,
    });
    vi.mocked(getSystemConfigurationCatalog).mockResolvedValue({
      items: [], pageNumber: 1, pageSize: 25, totalCount: 0, unclassifiedCount: 0,
      manualSettingsMetadataPresentCount: 0, manualSettingsMissingCount: 0,
      manualSettingsInactiveCount: 0, manualSettingsInvalidCount: 0,
      manualSettingsOptionalAbsentCount: 0,
    });
    vi.mocked(getSystemConfigurationRequests).mockResolvedValue({
      items: [requestItem({
        status: "APPROVED",
        canCancel: true,
        canApply: false,
      })],
      pageNumber: 1, pageSize: 25, totalCount: 1,
    });

    renderWithProviders(<SystemConfigurationPage />);
    fireEvent.click(await screen.findByRole("tab", { name: "Change Requests" }));

    const cancel = await screen.findByRole("button", { name: "Cancel" });
    expect(cancel).toBeInTheDocument();
    fireEvent.click(cancel);
    await waitFor(() => expect(cancelSystemConfigurationRequest).toHaveBeenCalledWith(
        "00000000-0000-4000-8000-000000000001",
        { requestConcurrencyVersion: "AQIDBAUGBwg=" },
      ));
  });

  it("offers stale-request rejection independently of the current canApprove eligibility", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: true, canCreateRequest: false, canEditRequest: false, canSubmit: false,
      canCancel: false, canApprove: true, canApply: false, canReadHistory: false,
    });
    vi.mocked(getSystemConfigurationCatalog).mockResolvedValue({
      items: [], pageNumber: 1, pageSize: 25, totalCount: 0, unclassifiedCount: 0,
      manualSettingsMetadataPresentCount: 0, manualSettingsMissingCount: 0,
      manualSettingsInactiveCount: 0, manualSettingsInvalidCount: 0,
      manualSettingsOptionalAbsentCount: 0,
    });
    vi.mocked(getSystemConfigurationApprovals).mockResolvedValue({
      items: [requestItem({
        status: "SUBMITTED",
        canApprove: false,
        canReject: true,
      })],
      pageNumber: 1, pageSize: 25, totalCount: 1,
    });

    renderWithProviders(<SystemConfigurationPage />);
    fireEvent.click(await screen.findByRole("tab", { name: "Approvals" }));

    expect(await screen.findByRole("button", { name: "Reject" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Approve" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Reject" }));
    await waitFor(() => expect(decideSystemConfigurationRequest).toHaveBeenCalledWith(
        "00000000-0000-4000-8000-000000000001",
        { decision: "REJECT", requestConcurrencyVersion: "AQIDBAUGBwg=" },
      ));
  });

  it("hides draft mutation controls after refreshed policy eligibility and permission are withdrawn", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: true, canCreateRequest: false, canEditRequest: true, canSubmit: true,
      canCancel: false, canApprove: false, canApply: false, canReadHistory: false,
    });
    vi.mocked(getSystemConfigurationCatalog).mockResolvedValue({
      items: [], pageNumber: 1, pageSize: 25, totalCount: 0, unclassifiedCount: 0,
      manualSettingsMetadataPresentCount: 0, manualSettingsMissingCount: 0,
      manualSettingsInactiveCount: 0, manualSettingsInvalidCount: 0,
      manualSettingsOptionalAbsentCount: 0,
    });
    const initialRequest = requestItem({
      status: "DRAFT",
      canEdit: true,
      canSubmit: true,
    });
    vi.mocked(getSystemConfigurationRequests).mockResolvedValue({
      items: [initialRequest],
      pageNumber: 1, pageSize: 25, totalCount: 1,
    });

    const { queryClient } = renderWithProviders(<SystemConfigurationPage />);
    fireEvent.click(await screen.findByRole("tab", { name: "Change Requests" }));
    fireEvent.click(await screen.findByRole("button", { name: "Edit draft" }));
    expect(screen.getByRole("form", { name: "Edit draft for database.command_timeout_seconds" }))
      .toBeInTheDocument();

    act(() => {
      queryClient.setQueryData(["platform-system-configuration", "requests", 1], {
        items: [requestItem({
          status: "DRAFT",
          requestConcurrencyVersion: "CQoLDA0ODxA=",
          canEdit: false,
          canSubmit: false,
        })],
        pageNumber: 1, pageSize: 25, totalCount: 1,
      });
      queryClient.setQueryData(["platform-system-configuration", "permissions"], {
        canRead: true, canCreateRequest: false, canEditRequest: false, canSubmit: false,
        canCancel: false, canApprove: false, canApply: false, canReadHistory: false,
      });
    });

    await waitFor(() => expect(screen.queryByRole("form", {
      name: "Edit draft for database.command_timeout_seconds",
    })).not.toBeInTheDocument());
    expect(screen.queryByRole("button", { name: "Edit draft" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Submit" })).not.toBeInTheDocument();
  });

  it("closes a selected draft when a still-editable refresh changes its rowversion", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: true, canCreateRequest: false, canEditRequest: true, canSubmit: true,
      canCancel: false, canApprove: false, canApply: false, canReadHistory: false,
    });
    vi.mocked(getSystemConfigurationCatalog).mockResolvedValue({
      items: [], pageNumber: 1, pageSize: 25, totalCount: 0, unclassifiedCount: 0,
      manualSettingsMetadataPresentCount: 0, manualSettingsMissingCount: 0,
      manualSettingsInactiveCount: 0, manualSettingsInvalidCount: 0,
      manualSettingsOptionalAbsentCount: 0,
    });
    vi.mocked(getSystemConfigurationRequests).mockResolvedValue({
      items: [requestItem({ status: "DRAFT", canEdit: true })],
      pageNumber: 1, pageSize: 25, totalCount: 1,
    });

    const { queryClient } = renderWithProviders(<SystemConfigurationPage />);
    fireEvent.click(await screen.findByRole("tab", { name: "Change Requests" }));
    fireEvent.click(await screen.findByRole("button", { name: "Edit draft" }));
    fireEvent.change(screen.getByLabelText("Proposed integer"), { target: { value: "77" } });
    expect(screen.getByRole("form", { name: "Edit draft for database.command_timeout_seconds" }))
      .toBeInTheDocument();

    act(() => {
      queryClient.setQueryData(["platform-system-configuration", "requests", 1], {
        items: [requestItem({
          status: "DRAFT",
          requestConcurrencyVersion: "CQoLDA0ODxA=",
          canEdit: true,
        })],
        pageNumber: 1, pageSize: 25, totalCount: 1,
      });
    });

    await waitFor(() => expect(screen.queryByRole("form", {
      name: "Edit draft for database.command_timeout_seconds",
    })).not.toBeInTheDocument());
    expect(screen.getByRole("button", { name: "Edit draft" })).toBeInTheDocument();
    expect(updateSystemConfigurationDraft).not.toHaveBeenCalled();
  });

  it("closes a selected catalog form when a refresh changes the target rowversion", async () => {
    vi.mocked(getSystemConfigurationPermissions).mockResolvedValue({
      canRead: true, canCreateRequest: true, canEditRequest: false, canSubmit: false,
      canCancel: false, canApprove: false, canApply: false, canReadHistory: false,
    });
    const catalogItem = (concurrencyVersion: string): SystemConfigurationCatalogItem => ({
      configurationKey: "database.command_timeout_seconds",
      category: "Database",
      valueType: "INTEGER",
      storageType: "PLAIN",
      readiness: "PRESENT",
      managementStatus: "HOLD",
      isEditable: true,
      requiresApproval: true,
      requiresRestart: true,
      versionNumber: 1,
      concurrencyVersion,
      createdAtUtc: "2026-01-01T00:00:00Z",
      updatedAtUtc: null,
      minimum: 1,
      maximum: 120,
    });
    vi.mocked(getSystemConfigurationCatalog).mockResolvedValue({
      items: [catalogItem("AQIDBAUGBwg=")],
      pageNumber: 1,
      pageSize: 25,
      totalCount: 1,
      unclassifiedCount: 0,
      manualSettingsMetadataPresentCount: 0,
      manualSettingsMissingCount: 0,
      manualSettingsInactiveCount: 0,
      manualSettingsInvalidCount: 0,
      manualSettingsOptionalAbsentCount: 0,
    });

    const { queryClient } = renderWithProviders(<SystemConfigurationPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Request change" }));
    expect(screen.getByRole("form", {
      name: "Create request for database.command_timeout_seconds",
    })).toBeInTheDocument();

    act(() => {
      queryClient.setQueryData(["platform-system-configuration", "catalog", "", 1], {
        items: [catalogItem("CQoLDA0ODxA=")],
        pageNumber: 1,
        pageSize: 25,
        totalCount: 1,
        unclassifiedCount: 0,
        manualSettingsMetadataPresentCount: 0,
        manualSettingsMissingCount: 0,
        manualSettingsInactiveCount: 0,
        manualSettingsInvalidCount: 0,
        manualSettingsOptionalAbsentCount: 0,
      });
    });

    await waitFor(() => expect(screen.queryByRole("form", {
      name: "Create request for database.command_timeout_seconds",
    })).not.toBeInTheDocument());
    expect(screen.getByRole("button", { name: "Request change" })).toBeInTheDocument();
    expect(createSystemConfigurationDraft).not.toHaveBeenCalled();
  });
});
