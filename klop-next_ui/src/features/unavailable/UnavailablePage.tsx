import { Link } from "react-router-dom";
import { brand } from "../../app/brand";
import { moduleRegistry } from "../../app/modules";
import { Button, PageHeading } from "../../components/ui";

const missingDependencies: Record<string, string> = {
  "Tenant Management": "A global tenant directory, details, membership summary, and tenant lifecycle APIs are not provided by the current API.",
  "User Management": "Global user search, listing, details, and account lifecycle APIs are not provided by the current API.",
  "Platform Administrators": "Administrator directory, role assignment, invitation, lifecycle, and activity APIs are not provided by the current API.",
  "Master data": "Only organization types are exposed; generic master-data discovery is not available.",
  Configuration: "Configuration listing and editing are not provided by the current API.",
  "Processing Monitor": "Processing batches, job status, and history are not provided by the current API.",
  "System Health": "Authorized dependency and service readiness data are not provided by the current API.",
  "Audit Logs": "Audit event search is not provided by the current API.",
  "Security Logs": "Security event history is not provided by the current API.",
  Notifications: "Notification delivery and history are not provided by the current API.",
};

const requiredContracts: Record<string, string[]> = {
  "Tenant Management": [
    "Authorized platform-wide tenant list and detail reads",
    "Approved tenant profile fields and lifecycle transition policy",
    "Tenant activity and cross-tenant membership summary",
  ],
  "User Management": [
    "Authorized global user search, pagination, and detail reads",
    "Approved account status and activation policy",
    "Tenant affiliation and safe activity contracts",
  ],
  "Platform Administrators": [
    "Administrator directory and effective platform permission reads",
    "Role assignment and revocation policy, including last-admin safeguards",
    "Administrator activity history",
  ],
  "Processing Monitor": [
    "Authorized processing job and batch list/detail contracts",
    "Server-defined status values and retry/action policy",
  ],
  "System Health": [
    "Authorized dependency health and readiness summary",
    "Safe operational fields and refresh policy",
  ],
  "Audit Logs": [
    "Authorized, paginated, filterable audit search",
    "Safe actor, target, action, and timestamp fields",
  ],
  "Security Logs": [
    "Authorized security event search and retention scope",
    "Safe event projection and access policy",
  ],
};

export function UnavailablePage({ module }: { module: string }) {
  const descriptor = moduleRegistry.find((entry) => entry.label === module);
  const Icon = descriptor?.icon;
  const requirements = requiredContracts[module] ?? [];

  return (
    <>
      <PageHeading
        eyebrow={`${brand.displayName} · ${descriptor?.group ?? "Portal"}`}
        title={module}
      />
      <section className="rounded-2xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900 sm:p-7">
        <div className="flex items-start gap-4">
          <div className="grid size-11 shrink-0 place-items-center rounded-xl bg-amber-50 text-amber-700 dark:bg-amber-950/40 dark:text-amber-300">
            {Icon && <Icon aria-hidden="true" className="size-5" />}
          </div>
          <div>
            <span className="inline-flex rounded-full bg-amber-50 px-2.5 py-1 text-[11px] font-semibold text-amber-800 dark:bg-amber-950/50 dark:text-amber-300">
              API integration blocked
            </span>
            <h2 className="mt-3 text-lg font-bold">This module has no verified data contract</h2>
            <p className="mt-2 max-w-3xl text-sm leading-6 text-slate-500 dark:text-slate-400">
              {missingDependencies[module] ?? descriptor?.description ?? "This module needs a supporting API contract before it can be connected."}
            </p>
          </div>
        </div>

        {requirements.length > 0 && (
          <div className="mt-6 rounded-xl border border-slate-200 p-4 dark:border-slate-800">
            <h3 className="text-xs font-bold uppercase tracking-wide text-slate-700 dark:text-slate-200">
              Contracts required before implementation can be connected
            </h3>
            <ul className="mt-3 grid gap-2 text-sm text-slate-600 dark:text-slate-300 sm:grid-cols-2">
              {requirements.map((requirement) => (
                <li key={requirement} className="flex gap-2">
                  <span aria-hidden="true" className="mt-2 size-1.5 shrink-0 rounded-full bg-amber-500" />
                  {requirement}
                </li>
              ))}
            </ul>
          </div>
        )}

        <p className="mt-5 text-xs leading-5 text-slate-500 dark:text-slate-400">
          This integration status is not an authorization decision. No placeholder records or guessed endpoints are used; backend permission checks remain authoritative.
        </p>
        <Link to="/" className="mt-5 inline-block">
          <Button variant="secondary">Return to overview</Button>
        </Link>
      </section>
    </>
  );
}
