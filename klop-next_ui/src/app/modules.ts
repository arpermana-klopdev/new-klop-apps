import {
  Activity,
  Bell,
  Building2,
  ClipboardList,
  Database,
  FileText,
  LayoutDashboard,
  LogOut,
  Settings2,
  ShieldCheck,
  UserRound,
  UsersRound,
  type LucideIcon,
} from "lucide-react";
import { PLATFORM_REGISTRATIONS_READ } from "./platformRegistrationPermissions";

export type PortalContext = "platform" | "personal" | "organization";
export type ModuleAvailability = "available" | "coming-soon";
export type NavigationGroup =
  | "Platform administration"
  | "Configuration"
  | "Operations & Monitoring"
  | "Workspace"
  | "Account"
  | "Tenant management";

export type ModuleDescriptor = {
  id: string;
  label: string;
  route: string | null;
  icon: LucideIcon;
  contexts: readonly PortalContext[];
  requiredCapability?: string;
  availability: ModuleAvailability;
  group: NavigationGroup;
  order: number;
  description: string;
  sidebar?: boolean;
};

const allContexts: readonly PortalContext[] = ["platform", "personal", "organization"];

export const moduleRegistry: readonly ModuleDescriptor[] = [
  {
    id: "overview",
    label: "Overview",
    route: "/",
    icon: LayoutDashboard,
    contexts: ["platform"],
    availability: "available",
    group: "Platform administration",
    order: 10,
    description: "Platform overview and verified administration summaries.",
  },
  {
    id: "personal-workspace",
    label: "My Workspace",
    route: "/workspace",
    icon: LayoutDashboard,
    contexts: ["personal", "organization"],
    availability: "available",
    group: "Workspace",
    order: 5,
    description: "Account-scoped tenant overview and links to existing profile and tenant features.",
  },
  {
    id: "tenants",
    label: "Tenant Management",
    route: "/platform/tenants",
    icon: Building2,
    contexts: ["platform"],
    availability: "coming-soon",
    group: "Platform administration",
    order: 20,
    description: "Global tenant directory and administration require Platform API contracts.",
  },
  {
    id: "user-directory",
    label: "User Management",
    route: "/users",
    icon: UsersRound,
    contexts: ["platform"],
    availability: "coming-soon",
    group: "Platform administration",
    order: 30,
    description: "Global user directory and account administration require Platform API contracts.",
  },
  {
    id: "platform-administrators",
    label: "Platform Administrators",
    route: "/platform/administrators",
    icon: ShieldCheck,
    contexts: ["platform"],
    availability: "coming-soon",
    group: "Platform administration",
    order: 40,
    description: "Administrator management requires authorized directory and role APIs.",
  },
  {
    id: "registrations",
    label: "Registration Center",
    route: "/registrations",
    icon: ClipboardList,
    contexts: ["platform"],
    requiredCapability: PLATFORM_REGISTRATIONS_READ,
    availability: "available",
    group: "Platform administration",
    order: 50,
    description: "Registration center for PERSONAL and ORGANIZATION workflows.",
  },
  {
    id: "personal-registrations",
    label: "PERSONAL Registrations",
    route: "/registrations/personal",
    icon: UserRound,
    contexts: ["platform"],
    availability: "available",
    group: "Platform administration",
    order: 51,
    description: "Personal registration queue and identity review.",
    sidebar: false,
  },
  {
    id: "organization-registrations",
    label: "ORGANIZATION Registrations",
    route: "/registrations/organization",
    icon: Building2,
    contexts: ["platform"],
    availability: "available",
    group: "Platform administration",
    order: 52,
    description: "Organization registration queue and review.",
    sidebar: false,
  },
  {
    id: "platform-setup",
    label: "Platform Setup",
    route: "/platform-setup",
    icon: Settings2,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 10,
    description: "Existing platform setup modules and protected configuration workflows.",
  },
  {
    id: "core-setup",
    label: "Core Setup",
    route: "/core-setup",
    icon: Database,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 20,
    description: "Structured Core configuration workspace; configuration remains unavailable pending gateway APIs.",
  },
  {
    id: "registration-setup",
    label: "Registration Setup",
    route: "/platform-setup/registration",
    icon: ClipboardList,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 30,
    description: "Read registration and onboarding policy from existing APIs.",
    sidebar: false,
  },
  {
    id: "legal-documents",
    label: "Legal Documents",
    route: "/platform-setup/legal-documents",
    icon: FileText,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 40,
    description: "View published Terms and protected document workflows.",
    sidebar: false,
  },
  {
    id: "master-data",
    label: "Master Data",
    route: "/platform-setup/master-data",
    icon: Database,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 50,
    description: "View supported tenant and organization reference data.",
    sidebar: false,
  },
  {
    id: "system-configuration",
    label: "System Configuration",
    route: "/platform-setup/system-configuration",
    icon: Settings2,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 60,
    description: "Protected metadata catalog and separately authorized change workflow.",
    sidebar: false,
  },
  {
    id: "setup-notifications",
    label: "Notifications",
    route: "/platform-setup/notifications",
    icon: Bell,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 70,
    description: "Existing template, approval, readiness, and history workflows.",
    sidebar: false,
  },
  {
    id: "access-approval",
    label: "Role & Permission Matrix",
    route: "/platform-setup/access-approval",
    icon: ShieldCheck,
    contexts: ["platform"],
    availability: "available",
    group: "Configuration",
    order: 80,
    description: "Database-driven permission matrix protected by API capabilities.",
    sidebar: false,
  },
  {
    id: "processing-monitor",
    label: "Processing Monitor",
    route: "/processing-monitor",
    icon: Activity,
    contexts: ["platform"],
    availability: "coming-soon",
    group: "Operations & Monitoring",
    order: 10,
    description: "Processing job and batch APIs are not available.",
  },
  {
    id: "system-health",
    label: "System Health",
    route: "/system-health",
    icon: Activity,
    contexts: ["platform"],
    availability: "coming-soon",
    group: "Operations & Monitoring",
    order: 20,
    description: "Authorized dependency health contracts are not available.",
  },
  {
    id: "audit-logs",
    label: "Audit Logs",
    route: "/audit-logs",
    icon: FileText,
    contexts: ["platform"],
    availability: "coming-soon",
    group: "Operations & Monitoring",
    order: 30,
    description: "Audit event search is not provided by the current API.",
  },
  {
    id: "security-logs",
    label: "Security Logs",
    route: "/security-logs",
    icon: ShieldCheck,
    contexts: ["platform"],
    availability: "coming-soon",
    group: "Operations & Monitoring",
    order: 40,
    description: "Security event history is not provided by the current API.",
  },
  {
    id: "my-tenants",
    label: "My Tenants",
    route: "/tenants",
    icon: Building2,
    contexts: allContexts,
    availability: "available",
    group: "Workspace",
    order: 10,
    description: "Account-scoped tenant workspaces returned by the existing API.",
  },
  {
    id: "members",
    label: "Members & roles",
    route: "/members",
    icon: UsersRound,
    contexts: ["organization"],
    availability: "available",
    group: "Tenant management",
    order: 10,
    description: "Use supported membership actions; the API enforces access.",
    sidebar: false,
  },
  {
    id: "profile",
    label: "My Profile",
    route: "/settings",
    icon: UserRound,
    contexts: allContexts,
    availability: "available",
    group: "Account",
    order: 10,
    description: "View the authenticated profile and theme preferences.",
    sidebar: false,
  },
  {
    id: "logout",
    label: "Logout",
    route: null,
    icon: LogOut,
    contexts: allContexts,
    availability: "available",
    group: "Account",
    order: 40,
    description: "End the authenticated session using the existing API.",
    sidebar: false,
  },
];

export function modulesForContext(context: PortalContext): ModuleDescriptor[] {
  return moduleRegistry
    .filter((module) => module.contexts.includes(context))
    .sort((left, right) => left.order - right.order);
}

export function moduleForRoute(route: string): ModuleDescriptor | undefined {
  return moduleRegistry.find((module) => module.route === route);
}
