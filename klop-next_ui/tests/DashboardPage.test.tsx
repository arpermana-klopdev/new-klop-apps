import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { getRegistrationPermissions, getRegistrationSummary } from "../src/features/registrations/api";
import { PLATFORM_REGISTRATIONS_READ } from "../src/app/platformRegistrationPermissions";
import { DashboardPage } from "../src/features/dashboard/DashboardPage";

const auth = vi.hoisted(() => ({
  profile: {
    userId: 7,
    displayName: "Ada Lovelace",
    email: "ada@example.com",
    emailVerifiedAtUtc: null,
  } as { userId?: number; displayName?: string; email?: string; emailVerifiedAtUtc?: string | null } | null,
}));

vi.mock("../src/features/registrations/api", () => ({
  getRegistrationPermissions: vi.fn(),
  getRegistrationSummary: vi.fn(),
}));

vi.mock("../src/app/AuthContext", () => ({
  useAuth: () => ({ profile: auth.profile }),
}));

function renderDashboard() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <DashboardPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe("DashboardPage", () => {
  beforeEach(() => {
    auth.profile = {
      userId: 7,
      displayName: "Ada Lovelace",
      email: "ada@example.com",
      emailVerifiedAtUtc: null,
    };
    vi.mocked(getRegistrationPermissions).mockReset();
    vi.mocked(getRegistrationSummary).mockReset();
  });

  it("does not display account memberships or fabricated platform metrics", async () => {
    vi.mocked(getRegistrationPermissions).mockResolvedValue({ permissions: [] });
    renderDashboard();

    expect(await screen.findByText(/required permission was not confirmed/i)).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Platform Overview" })).toBeInTheDocument();
    expect(screen.queryByText(/workspace memberships/i)).not.toBeInTheDocument();
    expect(screen.queryByText("My tenants")).not.toBeInTheDocument();
    expect(getRegistrationSummary).not.toHaveBeenCalled();

    const metrics = within(screen.getByRole("region", { name: "Platform summary metrics" }));
    expect(metrics.getAllByText("—")).toHaveLength(7);
    expect(metrics.queryByText("0")).not.toBeInTheDocument();
  });

  it("shows registration summaries only after the backend permission is confirmed", async () => {
    vi.mocked(getRegistrationPermissions).mockResolvedValue({
      permissions: [PLATFORM_REGISTRATIONS_READ],
    });
    vi.mocked(getRegistrationSummary).mockImplementation(async (type) =>
      type === "PERSONAL"
        ? {
            registrationType: "PERSONAL",
            totalRegistrations: 12,
            pendingEmailVerification: 3,
            emailVerified: 9,
            pendingReview: 2,
          }
        : {
            registrationType: "ORGANIZATION",
            totalRegistrations: 8,
            pendingEmailVerification: 1,
            emailVerified: 7,
            pendingReview: 4,
          },
    );
    renderDashboard();

    expect(await screen.findByRole("cell", { name: "Total registrations, PERSONAL: 12" })).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "Pending review, ORGANIZATION: 4" })).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "Approved registrations, PERSONAL: unavailable" })).toHaveTextContent("—");
    expect(screen.getByRole("cell", { name: "Rejected registrations, ORGANIZATION: unavailable" })).toHaveTextContent("—");
    expect(getRegistrationSummary).toHaveBeenCalledTimes(2);
  });

  it("fails closed when the permission API fails", async () => {
    vi.mocked(getRegistrationPermissions).mockRejectedValue(new Error("Service unavailable."));
    renderDashboard();

    expect(await screen.findByText(/access could not be verified/i)).toBeInTheDocument();
    expect(getRegistrationSummary).not.toHaveBeenCalled();
    expect(screen.getByRole("region", { name: "Platform summary metrics" })).toBeInTheDocument();
  });

  it("does not request registration data without an authenticated backend user identifier", async () => {
    auth.profile = { displayName: "Ada Lovelace" };
    renderDashboard();

    expect(await screen.findByText(/required permission was not confirmed/i)).toBeInTheDocument();
    expect(getRegistrationPermissions).not.toHaveBeenCalled();
    expect(getRegistrationSummary).not.toHaveBeenCalled();
  });
});
