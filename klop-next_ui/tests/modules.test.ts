import { describe, expect, it } from "vitest";
import { moduleForRoute, moduleRegistry, modulesForContext } from "../src/app/modules";
import { PLATFORM_REGISTRATIONS_READ } from "../src/app/platformRegistrationPermissions";

describe("portal module registry", () => {
  it("resolves current and unavailable routes from one registry", () => {
    expect(moduleForRoute("/")).toMatchObject({
      id: "overview",
      availability: "available",
    });
    expect(moduleForRoute("/platform/tenants")).toMatchObject({
      id: "tenants",
      availability: "coming-soon",
    });
    expect(moduleForRoute("/audit-logs")).toMatchObject({
      id: "audit-logs",
      availability: "coming-soon",
    });
    expect(moduleForRoute("/not-registered")).toBeUndefined();
  });

  it("keeps the existing platform, workspace, and tenant context module sets distinct", () => {
    const platformIds = modulesForContext("platform").map((module) => module.id);
    const organizationIds = modulesForContext("organization").map((module) => module.id);
    const personalIds = modulesForContext("personal").map((module) => module.id);

    expect(platformIds).toContain("user-directory");
    expect(platformIds).toContain("platform-administrators");
    expect(platformIds).toContain("registrations");
    expect(platformIds).toContain("platform-setup");
    expect(platformIds).toContain("core-setup");
    expect(platformIds).not.toContain("my-tenants");
    expect(platformIds).not.toContain("members");
    expect(organizationIds).toContain("members");
    expect(organizationIds).toContain("my-tenants");
    expect(organizationIds).not.toContain("personal-registrations");
    expect(personalIds).toContain("profile");
    expect(personalIds).toContain("my-tenants");
    expect(personalIds).not.toContain("members");
    expect(moduleRegistry.find((module) => module.id === "my-tenants"))
      .toMatchObject({ route: "/tenants", sidebar: false });
  });

  it("keeps existing setup subroutes nested within the Configuration group", () => {
    const setupSections = moduleRegistry.filter(
      (module) => module.group === "Configuration" && module.sidebar === false,
    );

    expect(setupSections.map((module) => module.route)).toEqual([
      "/platform-setup/registration",
      "/platform-setup/legal-documents",
      "/platform-setup/master-data",
      "/platform-setup/system-configuration",
      "/platform-setup/notifications",
      "/platform-setup/access-approval",
    ]);
    expect(moduleRegistry.filter((module) => module.group === "Configuration" && module.sidebar !== false)
      .map((module) => module.id)).toEqual(["platform-setup", "core-setup"]);
  });

  it("declares only server-confirmed registration capability and disables unsupported modules", () => {
    expect(moduleRegistry.find((module) => module.id === "registrations")?.requiredCapability)
      .toBe(PLATFORM_REGISTRATIONS_READ);
    expect(moduleRegistry.filter((module) => module.id !== "registrations")
      .every((module) => module.requiredCapability === undefined)).toBe(true);
    expect(moduleRegistry.find((module) => module.id === "tenants")?.availability).toBe("coming-soon");
    expect(moduleRegistry.find((module) => module.id === "processing-monitor")?.availability).toBe("coming-soon");
  });
});
