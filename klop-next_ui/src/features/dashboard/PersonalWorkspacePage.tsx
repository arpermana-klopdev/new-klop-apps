import { ArrowRight, Bell, Building2, UserRound } from "lucide-react";
import { Link } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { getMyTenants } from "../../api/tenants";
import { toApiRequestError } from "../../api/client";
import { Button, Notice, PageHeading, Skeleton, StatusBadge } from "../../components/ui";

export function PersonalWorkspacePage() {
  const tenantsQuery = useQuery({ queryKey: ["tenants"], queryFn: getMyTenants });
  const tenants = tenantsQuery.data ?? [];

  return (
    <>
      <PageHeading
        eyebrow="Personal workspace"
        title="My Workspace"
        description="Your account-scoped overview. Tenant access and statuses come from the authenticated API."
        action={
          <Link to="/settings">
            <Button variant="secondary">
              <UserRound aria-hidden="true" className="size-4" />
              Profile &amp; settings
            </Button>
          </Link>
        }
      />

      {tenantsQuery.isError && (
        <div className="mb-5">
          <Notice>{toApiRequestError(tenantsQuery.error).message}</Notice>
          <Button
            className="mt-3"
            size="sm"
            variant="secondary"
            onClick={() => void tenantsQuery.refetch()}
          >
            Retry tenant overview
          </Button>
        </div>
      )}

      <div className="grid gap-5 lg:grid-cols-[1.4fr_.6fr]">
        <section className="rounded-2xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900 sm:p-6">
          <div className="mb-5 flex items-center justify-between gap-3">
            <div className="flex items-center gap-3">
              <span className="grid size-10 place-items-center rounded-xl bg-blue-50 text-blue-600 dark:bg-blue-950/50 dark:text-blue-300">
                <Building2 aria-hidden="true" className="size-5" />
              </span>
              <div>
                <h2 className="text-sm font-bold">My Tenants</h2>
                <p className="mt-1 text-xs text-slate-500">Only tenants returned for your account.</p>
              </div>
            </div>
            <Link
              to="/tenants"
              className="inline-flex items-center gap-1 text-xs font-semibold text-brand-700 hover:underline dark:text-blue-300"
            >
              Open directory <ArrowRight aria-hidden="true" className="size-3.5" />
            </Link>
          </div>

          {tenantsQuery.isPending ? (
            <div role="status" aria-label="Loading your tenants" className="space-y-3">
              <Skeleton className="h-16" />
              <Skeleton className="h-16" />
            </div>
          ) : tenantsQuery.isError ? (
            <p className="rounded-xl border border-dashed border-slate-300 px-4 py-6 text-center text-sm text-slate-500 dark:border-slate-700">
              Your tenant overview is unavailable.
            </p>
          ) : tenants.length === 0 ? (
            <div className="rounded-xl border border-dashed border-slate-300 px-4 py-8 text-center dark:border-slate-700">
              <p className="text-sm font-semibold">No tenant workspaces found</p>
              <p className="mt-1 text-xs text-slate-500">Create or join a tenant to see it here.</p>
              <Link to="/tenants" className="mt-4 inline-block">
                <Button size="sm">View My Tenants</Button>
              </Link>
            </div>
          ) : (
            <ul className="divide-y divide-slate-100 dark:divide-slate-800">
              {tenants.slice(0, 5).map((tenant, index) => (
                <li
                  key={`${tenant.tenantId ?? "tenant"}-${index}`}
                  className="flex flex-wrap items-center justify-between gap-3 py-3"
                >
                  <div className="min-w-0">
                    <p className="truncate text-sm font-semibold">{tenant.displayName ?? "Unnamed tenant"}</p>
                    <p className="mt-1 truncate text-xs text-slate-500">
                      {tenant.tenantCode ?? "Code unavailable"} · {tenant.tenantTypeCode ?? "Type unavailable"}
                    </p>
                  </div>
                  <StatusBadge value={tenant.membershipStatusCode ?? "Unavailable"} />
                </li>
              ))}
            </ul>
          )}
        </section>

        <div className="space-y-5">
          <section className="rounded-2xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900">
            <div className="flex items-center gap-3">
              <span className="grid size-10 place-items-center rounded-xl bg-amber-50 text-amber-600 dark:bg-amber-950/40 dark:text-amber-300">
                <Bell aria-hidden="true" className="size-5" />
              </span>
              <div>
                <h2 className="text-sm font-bold">Notifications</h2>
                <p className="mt-1 text-xs text-slate-500">Personal notification inbox is not exposed by the current API.</p>
              </div>
            </div>
            <p className="mt-4 rounded-lg border border-dashed border-slate-300 px-3 py-4 text-center text-xs text-slate-500 dark:border-slate-700">
              Notification data unavailable
            </p>
          </section>

          <section className="rounded-2xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900">
            <h2 className="text-sm font-bold">Account security</h2>
            <p className="mt-2 text-xs leading-5 text-slate-500">
              Session restoration and sign-out use the existing authentication API. Session listings and password changes are not available.
            </p>
            <Link to="/settings" className="mt-4 inline-block text-xs font-semibold text-brand-700 hover:underline dark:text-blue-300">
              Review profile and session options
            </Link>
          </section>
        </div>
      </div>
    </>
  );
}
