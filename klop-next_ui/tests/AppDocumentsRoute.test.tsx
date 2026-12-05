import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { describe, expect, it, vi } from "vitest";
import { App } from "../src/app/App";

vi.mock("../src/app/AuthContext", () => ({
  useAuth: () => ({
    status: "signedOut",
    error: null,
    restoreSession: vi.fn(),
  }),
}));

vi.mock("../src/features/auth/RegistrationFlowContext", () => ({
  RegistrationFlowProvider: ({ children }: { children?: import("react").ReactNode }) => children,
}));

vi.mock("../src/features/auth/LoginPage", () => ({
  LoginPage: () => <h1>Signed-out login screen</h1>,
}));

describe("Documents route authentication", () => {
  it("redirects signed-out visitors away from /documents", async () => {
    render(
      <MemoryRouter initialEntries={["/documents"]}>
        <App />
      </MemoryRouter>,
    );

    expect(await screen.findByRole("heading", { name: "Signed-out login screen" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Documents" })).not.toBeInTheDocument();
  });
});
