import { useState } from "react";
import { ArrowUpRight, FileText, FolderClosed, History, LockKeyhole, Upload } from "lucide-react";
import { Button, Notice, PageHeading } from "../../components/ui";
import {
  unavailableDocumentManagementApi,
  type DocumentManagementApi,
} from "./api";

type WorkspaceTab = "documents" | "groups" | "uploads";

const tabs: Array<{ id: WorkspaceTab; label: string; icon: typeof FileText }> = [
  { id: "documents", label: "All Documents", icon: FileText },
  { id: "groups", label: "Document Groups", icon: FolderClosed },
  { id: "uploads", label: "Upload History", icon: History },
];

function TabContent({ tab }: { tab: WorkspaceTab }) {
  if (tab === "groups") {
    return (
      <div className="rounded-2xl border border-slate-200 bg-white p-6 dark:border-slate-800 dark:bg-slate-900">
        <h2 className="font-semibold">Document groups unavailable</h2>
        <p className="mt-2 text-sm text-slate-500 dark:text-slate-400">
          Group listing, editing, and membership changes require tenant-scoped Platform gateway
          operations. No group records have been requested or created.
        </p>
      </div>
    );
  }

  if (tab === "uploads") {
    return (
      <div className="rounded-2xl border border-slate-200 bg-white p-6 dark:border-slate-800 dark:bg-slate-900">
        <h2 className="font-semibold">Upload outcomes</h2>
        <p className="mt-2 text-sm text-slate-500 dark:text-slate-400">
          Persisted upload history is not available from the Platform API. This view will show
          actual outcomes from the current session when document intake is enabled; no uploads
          have been submitted in this session.
        </p>
      </div>
    );
  }

  return (
    <div className="overflow-hidden rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
      <div className="grid gap-3 border-b border-slate-100 p-4 dark:border-slate-800 sm:grid-cols-[minmax(12rem,1fr)_12rem_12rem]">
        <label className="sr-only" htmlFor="document-search">Search documents</label>
        <input
          id="document-search"
          className="field-control"
          placeholder="Search documents"
          disabled
          aria-describedby="document-filter-note"
        />
        <label className="sr-only" htmlFor="document-type-filter">Document type</label>
        <select id="document-type-filter" className="field-control" disabled aria-describedby="document-filter-note">
          <option>All document types</option>
        </select>
        <label className="sr-only" htmlFor="document-status-filter">Review status</label>
        <select id="document-status-filter" className="field-control" disabled aria-describedby="document-filter-note">
          <option>All review statuses</option>
        </select>
        <p id="document-filter-note" className="text-xs text-slate-500 dark:text-slate-400 sm:col-span-3">
          Search and filters will be enabled when tenant-scoped document data is available.
        </p>
      </div>
      <div className="p-8 text-center sm:p-12">
        <div className="mx-auto grid size-12 place-items-center rounded-2xl bg-slate-100 text-slate-500 dark:bg-slate-800 dark:text-slate-300">
          <FileText aria-hidden="true" className="size-6" />
        </div>
        <h2 className="mt-4 font-semibold">Document records are unavailable</h2>
        <p className="mx-auto mt-2 max-w-xl text-sm text-slate-500 dark:text-slate-400">
          The published Platform API has no tenant-scoped Document Management gateway. No
          document records or counts are shown.
        </p>
      </div>
    </div>
  );
}

export function DocumentsPage({
  gateway = unavailableDocumentManagementApi,
}: {
  gateway?: DocumentManagementApi;
}) {
  const [activeTab, setActiveTab] = useState<WorkspaceTab>("documents");

  return (
    <div>
      <PageHeading
        eyebrow="Tenant workspace"
        title="Documents"
        description="Secure document intake, organization, version review, and private preview."
        action={
          <div className="flex flex-wrap gap-2">
            <Button
              type="button"
              disabled
              title="A published tenant upload policy and Platform intake gateway are required."
            >
              <Upload aria-hidden="true" className="size-4" />
              Upload PDFs
            </Button>
            <Button
              type="button"
              variant="secondary"
              disabled
              title="Manual Run requires an approved Platform contract and durable Core job implementation."
            >
              Manual Run
              <ArrowUpRight aria-hidden="true" className="size-4" />
            </Button>
          </div>
        }
      />

      <div className="mb-5 grid gap-3 sm:grid-cols-2">
        <div className="flex items-start gap-3 rounded-xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900">
          <LockKeyhole aria-hidden="true" className="mt-0.5 size-4 shrink-0 text-brand-600" />
          <div>
            <h2 className="text-sm font-semibold">Tenant context not selected</h2>
            <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
              The authenticated Platform context does not expose a selected tenant or
              document-specific permission. No tenant identifier is sent.
            </p>
          </div>
        </div>
        <div className="rounded-xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900">
          <h2 className="text-sm font-semibold">Run is unavailable</h2>
          <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
            Upload and review never start processing. Manual Run stays disabled until both the
            Platform Run contract and durable Core job implementation are verified.
          </p>
        </div>
      </div>

      <div className="mb-5">
        <Notice kind="info">
          This authenticated workspace is unavailable until the Platform publishes the
          tenant-scoped gateway and effective capabilities. The browser does not call Core or
          assume a service permission. Missing operations:{" "}
          {gateway.availability.missingOperations.join(", ")}.
        </Notice>
      </div>

      <div className="mb-4 border-b border-slate-200 dark:border-slate-800">
        <div role="tablist" aria-label="Document workspace" className="flex flex-wrap gap-1">
          {tabs.map(({ id, label, icon: Icon }) => (
            <button
              key={id}
              id={`documents-tab-${id}`}
              type="button"
              role="tab"
              aria-selected={activeTab === id}
              aria-controls="documents-tab-panel"
              tabIndex={activeTab === id ? 0 : -1}
              onKeyDown={(event) => {
                const currentIndex = tabs.findIndex((tab) => tab.id === id);
                const nextIndex =
                  event.key === "ArrowRight"
                    ? (currentIndex + 1) % tabs.length
                    : event.key === "ArrowLeft"
                      ? (currentIndex - 1 + tabs.length) % tabs.length
                      : event.key === "Home"
                        ? 0
                        : event.key === "End"
                          ? tabs.length - 1
                          : currentIndex;
                if (nextIndex === currentIndex) return;
                event.preventDefault();
                const nextTab = tabs[nextIndex];
                if (!nextTab) return;
                setActiveTab(nextTab.id);
                document.getElementById(`documents-tab-${nextTab.id}`)?.focus();
              }}
              onClick={() => setActiveTab(id)}
              className={`inline-flex min-h-11 items-center gap-2 border-b-2 px-3 text-sm font-medium focus-visible:outline focus-visible:outline-2 focus-visible:outline-brand-600 ${
                activeTab === id
                  ? "border-brand-600 text-brand-700 dark:text-blue-300"
                  : "border-transparent text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-white"
              }`}
            >
              <Icon aria-hidden="true" className="size-4" />
              {label}
            </button>
          ))}
        </div>
      </div>

      <section
        id="documents-tab-panel"
        role="tabpanel"
        aria-labelledby={`documents-tab-${activeTab}`}
        tabIndex={0}
      >
        <TabContent tab={activeTab} />
      </section>
    </div>
  );
}
