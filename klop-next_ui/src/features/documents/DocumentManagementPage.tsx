import { FileText, LockKeyhole, Upload, Workflow } from "lucide-react";
import { Link, useParams } from "react-router-dom";
import { Button, Notice, PageHeading } from "../../components/ui";

const capabilities = [
  {
    title: "Document directory and versions",
    icon: FileText,
    core: "Document types, groups, documents, immutable versions, review history, and private PDF content routes are defined in Core API.",
    gateway: "No corresponding browser-facing Platform API gateway contract is currently available.",
  },
  {
    title: "PDF upload",
    icon: Upload,
    core: "Core API defines single-version upload and idempotent batch upload with server-side PDF and policy validation.",
    gateway: "The browser cannot safely call Core API directly; Platform-to-Core identity forwarding is not implemented.",
  },
  {
    title: "Review and approval",
    icon: Workflow,
    core: "Core API records decisions against an exact document version and provides review history.",
    gateway: "No authorized Platform API gateway operations are available to this UI.",
  },
  {
    title: "Document configuration",
    icon: LockKeyhole,
    core: "Core API defines scoped configuration history, drafts, publishing, and effective tenant configuration.",
    gateway: "No Platform API gateway route exposes these operations to the portal.",
  },
] as const;

export function DocumentManagementPage() {
  const { tenantId } = useParams<{ tenantId: string }>();

  return (
    <>
      <PageHeading
        eyebrow={`Tenant workspace · Tenant ${tenantId ?? "unavailable"}`}
        title="Document Management"
        description="Tenant-scoped document intake, immutable versions, and review. No document data is shown until a browser-facing gateway is available."
        action={
          <Link to="/tenants">
            <Button variant="secondary">Back to My Tenants</Button>
          </Link>
        }
      />

      <div className="mb-6">
        <Notice kind="info">
          Document operations are currently blocked at the integration boundary. Core API contracts exist, but the portal's Platform API does not expose a document gateway. This page does not call Core API directly or fabricate document, review, or processing data.
        </Notice>
      </div>

      <section aria-label="Document API readiness" className="grid gap-4 xl:grid-cols-2">
        {capabilities.map(({ title, icon: Icon, core, gateway }) => (
          <article
            key={title}
            className="rounded-2xl border border-slate-200 bg-white p-5 shadow-soft dark:border-slate-800 dark:bg-slate-900 sm:p-6"
          >
            <div className="flex items-center gap-3">
              <span className="grid size-10 place-items-center rounded-xl bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-300">
                <Icon aria-hidden="true" className="size-5" />
              </span>
              <h2 className="text-sm font-bold">{title}</h2>
            </div>
            <dl className="mt-5 space-y-4 text-xs leading-5">
              <div>
                <dt className="font-semibold text-slate-700 dark:text-slate-200">Core API contract</dt>
                <dd className="mt-1 text-slate-500 dark:text-slate-400">{core}</dd>
              </div>
              <div>
                <dt className="font-semibold text-amber-800 dark:text-amber-300">Portal integration status</dt>
                <dd className="mt-1 text-slate-500 dark:text-slate-400">{gateway}</dd>
              </div>
            </dl>
            <p className="mt-5 rounded-lg border border-dashed border-slate-300 px-3 py-3 text-center text-xs font-medium text-slate-500 dark:border-slate-700">
              Backend unavailable to this portal
            </p>
          </article>
        ))}
      </section>

      <section className="mt-5 rounded-2xl border border-slate-200 bg-white p-5 dark:border-slate-800 dark:bg-slate-900 sm:p-6">
        <h2 className="text-sm font-bold">Processing capability</h2>
        <p className="mt-2 text-xs leading-5 text-slate-500 dark:text-slate-400">
          The current Core document lifecycle does not create processing jobs and does not provide OCR or AI processing. Job status, processing summaries, and generated outputs are therefore unavailable rather than shown as estimates.
        </p>
      </section>
    </>
  );
}
