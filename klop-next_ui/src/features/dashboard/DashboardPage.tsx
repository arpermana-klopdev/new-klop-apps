import { Activity, Building2, CircleHelp, FileText, UsersRound } from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import { getRegistrationSummary, type RegistrationType } from "../registrations/api";
import { useAuth } from "../../app/AuthContext";
import { usePlatformRegistrationPermissions } from "../../app/platformRegistrationPermissions";
import { Notice, PageHeading, Skeleton } from "../../components/ui";

const registrationTypes: RegistrationType[] = ["PERSONAL", "ORGANIZATION"];

const summaryMetrics = [
  { label: "Total Tenants", icon: Building2 },
  { label: "Active Tenants", icon: Building2 },
  { label: "Total Users", icon: UsersRound },
  { label: "Active Users", icon: UsersRound },
  { label: "Pending Registrations", icon: FileText },
  { label: "Active Processing Jobs", icon: Activity },
  { label: "Failed Processing Jobs", icon: CircleHelp },
] as const;

const registrationMetrics = [
  { key: "totalRegistrations", label: "Total registrations" },
  { key: "pendingEmailVerification", label: "Pending email verification" },
  { key: "pendingReview", label: "Pending review" },
  { key: null, label: "Approved registrations" },
  { key: null, label: "Rejected registrations" },
] as const;

const tenantOverview = [
  "Personal tenants",
  "Organization tenants",
  "Active tenants",
  "Pending tenants",
  "Suspended tenants",
] as const;

const healthServices = [
  "KLOP Next Platform API",
  "KLOP Core API",
  "KlopPlatformDB",
  "KlopCoreDB",
  "AWS S3",
  "Azure Document Intelligence",
  "Azure AI",
] as const;

export function DashboardPage() {
  const { profile } = useAuth();
  const permissionsQuery = usePlatformRegistrationPermissions(profile?.userId);
  const canReadRegistrations =
    profile?.userId !== undefined &&
    permissionsQuery.isSuccess &&
    !permissionsQuery.isFetching &&
    permissionsQuery.data.permissions.includes("platform.registrations.read");
  const personalSummary = useQuery({
    queryKey: ["dashboard", "registration-summary", profile?.userId, "PERSONAL"],
    queryFn: () => getRegistrationSummary("PERSONAL"),
    enabled: canReadRegistrations,
    retry: false,
  });
  const organizationSummary = useQuery({
    queryKey: ["dashboard", "registration-summary", profile?.userId, "ORGANIZATION"],
    queryFn: () => getRegistrationSummary("ORGANIZATION"),
    enabled: canReadRegistrations,
    retry: false,
  });
  const summaries = {
    PERSONAL: personalSummary,
    ORGANIZATION: organizationSummary,
  };
  const canShowRegistrationData = canReadRegistrations && registrationTypes.some(
    (type) => summaries[type].data !== undefined,
  );

  return (
    <>
      <PageHeading
        eyebrow="Platform administration"
        title="Platform Overview"
        description="A concise view of platform-wide operational summaries returned by authorized APIs."
      />

      <section aria-label="Platform summary metrics" className="mb-8 grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        {summaryMetrics.map(({ label, icon: Icon }) => (
          <article
            key={label}
            className="flex min-h-24 items-center gap-3 rounded-xl border border-slate-200 bg-white px-4 py-3 shadow-soft dark:border-slate-800 dark:bg-slate-900"
          >
            <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-slate-100 text-slate-500 dark:bg-slate-800 dark:text-slate-300">
              <Icon aria-hidden="true" className="size-4" />
            </span>
            <div className="min-w-0">
              <p className="truncate text-xs font-medium text-slate-500 dark:text-slate-400">{label}</p>
              <p className="mt-1 text-xl font-bold text-slate-900 dark:text-white" aria-label={`${label}: unavailable`}>
                —
              </p>
            </div>
          </article>
        ))}
      </section>

      <div className="grid gap-5 xl:grid-cols-2">
        <section
          aria-labelledby="tenant-overview-heading"
          className="rounded-xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900"
        >
          <div className="mb-4">
            <h2 id="tenant-overview-heading" className="text-sm font-bold">Tenant overview</h2>
            <p className="mt-1 text-xs text-slate-500">Platform-wide tenant counts are not currently available.</p>
          </div>
          <dl className="divide-y divide-slate-100 dark:divide-slate-800">
            {tenantOverview.map((label) => (
              <div key={label} className="flex items-center justify-between gap-4 py-2.5 text-sm">
                <dt className="text-slate-600 dark:text-slate-300">{label}</dt>
                <dd className="font-semibold text-slate-500" aria-label={`${label}: unavailable`}>—</dd>
              </div>
            ))}
          </dl>
        </section>

        <section
          aria-labelledby="registration-overview-heading"
          className="rounded-xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900"
        >
          <div className="mb-4">
            <h2 id="registration-overview-heading" className="text-sm font-bold">Registration overview</h2>
            <p className="mt-1 text-xs text-slate-500">Counts are shown only after the registration read permission is verified.</p>
          </div>
          {profile?.userId !== undefined &&
          (permissionsQuery.isPending || permissionsQuery.isFetching) ? (
            <div role="status" aria-label="Checking registration permission" className="space-y-2">
              <Skeleton className="h-8" />
              <Skeleton className="h-8" />
            </div>
          ) : permissionsQuery.isError ? (
            <Notice>Registration access could not be verified. No registration summaries are shown.</Notice>
          ) : !canReadRegistrations ? (
            <p className="rounded-lg border border-dashed border-slate-300 px-4 py-5 text-center text-sm text-slate-500 dark:border-slate-700">
              Registration summaries are hidden because the required permission was not confirmed.
            </p>
          ) : (
            <>
              {(personalSummary.isError || organizationSummary.isError) && (
                <Notice>
                  One or more registration summaries could not be loaded. Missing values are shown as unavailable.
                </Notice>
              )}
              {personalSummary.isPending || organizationSummary.isPending ? (
                <div role="status" aria-label="Loading registration summaries" className="mt-3 space-y-2">
                  <Skeleton className="h-8" />
                  <Skeleton className="h-8" />
                </div>
              ) : null}
              <div className="mt-3 overflow-x-auto">
                <table className="w-full min-w-[400px] text-left text-sm">
                  <thead>
                    <tr className="border-b border-slate-100 text-[11px] uppercase tracking-wide text-slate-500 dark:border-slate-800">
                      <th scope="col" className="py-2 pr-3 font-semibold">Status</th>
                      <th scope="col" className="px-3 py-2 font-semibold">Personal</th>
                      <th scope="col" className="px-3 py-2 font-semibold">Organization</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                    {registrationMetrics.map(({ key, label }) => (
                      <tr key={label}>
                        <th scope="row" className="py-2.5 pr-3 font-medium text-slate-600 dark:text-slate-300">{label}</th>
                        {registrationTypes.map((type) => {
                          const query = summaries[type];
                          const value = key ? query.data?.[key] : undefined;
                          return (
                            <td
                              key={type}
                              className="px-3 py-2.5 font-semibold text-slate-900 dark:text-white"
                              aria-label={`${label}, ${type}: ${value === undefined ? "unavailable" : value}`}
                            >
                              {value === undefined ? "—" : value.toLocaleString()}
                            </td>
                          );
                        })}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {!canShowRegistrationData && !personalSummary.isPending && !organizationSummary.isPending && (
                <p className="mt-3 text-xs text-slate-500">Summary data is unavailable from the API.</p>
              )}
            </>
          )}
        </section>

        <section
          aria-labelledby="system-health-heading"
          className="rounded-xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900"
        >
          <div className="mb-4">
            <h2 id="system-health-heading" className="text-sm font-bold">System health</h2>
            <p className="mt-1 text-xs text-slate-500">Health is not reported without an authorized Platform API contract.</p>
          </div>
          <dl className="grid gap-x-6 sm:grid-cols-2">
            {healthServices.map((service) => (
              <div key={service} className="flex items-center justify-between gap-3 border-b border-slate-100 py-2.5 text-xs dark:border-slate-800">
                <dt className="text-slate-600 dark:text-slate-300">{service}</dt>
                <dd className="shrink-0 font-semibold text-slate-500" aria-label={`${service}: unavailable`}>—</dd>
              </div>
            ))}
          </dl>
        </section>

        <section
          aria-labelledby="recent-activity-heading"
          className="rounded-xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900"
        >
          <div className="mb-4">
            <h2 id="recent-activity-heading" className="text-sm font-bold">Recent administrative activities</h2>
            <p className="mt-1 text-xs text-slate-500">Activity history requires an authorized audit API.</p>
          </div>
          <p className="rounded-lg border border-dashed border-slate-300 px-4 py-8 text-center text-sm text-slate-500 dark:border-slate-700">
            Activity data is unavailable.
          </p>
        </section>
      </div>
    </>
  );
}
