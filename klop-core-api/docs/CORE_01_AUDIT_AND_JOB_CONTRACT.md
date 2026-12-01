# CORE-01 baseline audit and v1.1 document-management implementation

**Status: implementation in draft PR for owner review; not merged or deployed.**
The owner-approved KLOP-CORE-IMPLEMENTATION-01 v1.1 scope supersedes
conflicting v1.0 design-only instructions. This implementation is limited to
`klop-core-api/`; it does not change Platform, UI, SQL Server, frozen artifacts,
Studio snapshots, secrets, or user data.

Roadmap crosswalk: frozen `KLOP-MVP-3ROADMAPS-FROZEN-20261201`,
CORE-01/S02/S03/S06/S07 and CORE-02/S10, with document/review prerequisites
for CORE-03. Dependencies: Platform P03/D01 and UI U02. The 6 December 2026
local MVP remains a target, not a PASS.

## Audited baseline

The original `main` baseline was
[`f969b17aa6179b84d43abb650eff5712aa8316c1`](https://github.com/arpermana-klopdev/new-klop-apps/commit/f969b17aa6179b84d43abb650eff5712aa8316c1);
the latest main reconciled for v1.1 was `f825872`, merged into this work
branch by merge commit `8557346`. The initial baseline evidence is pinned to
the former commit:

- [Core solution and API startup](https://github.com/arpermana-klopdev/new-klop-apps/tree/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/src)
- [Architecture and API contracts](https://github.com/arpermana-klopdev/new-klop-apps/tree/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/docs)
- [Core unit and integration tests](https://github.com/arpermana-klopdev/new-klop-apps/tree/f969b17aa6179b84d43abb650eff5712aa8316c1/klop-core-api/tests)
- [Core CI workflow](https://github.com/arpermana-klopdev/new-klop-apps/blob/f969b17aa6179b84d43abb650eff5712aa8316c1/.github/workflows/klop-core-ci.yml)

The baseline is a .NET 10 Clean Architecture service using MVC controllers,
attribute routing, and `MapControllers()`; it does not use Minimal APIs or
`MapPath`. API-key authentication uses `X-API-Key`; the seeded
`KLOP_PLATFORM_APP` account has type `APPLICATION`. Authorization is
database-backed and denies unmapped permissions by default. A static service
key identifies a service account, not a tenant or human actor.

Before this v1.1 change, Development initialized SQLite `KlopCoreDB` v1 and
the Worker was a console placeholder. Neither OCR/AI processing nor business
document flows were implemented. SQL Server remains HOLD. The historical
Studio SQLite snapshot SHA-256 is
`e5c494f90d02e284ea85419a9322fab214d48db386bfbbc6919c20e49d35b96f`; v1 and
the committed snapshot remain unchanged.

## Delivered v1.1 slice

- Additive SQLite v2 migration/seed for tenant groups and memberships,
  documents and immutable versions, upload batches/items, append-only version
  review decisions, scoped versioned configuration, and document audit.
- RS256 Platform assertion verification bound to the authenticated
  service-account ID; tenant/actor claims are trusted only after issuer,
  audience, lifetime, signature, and scope checks.
- MVC APIs for document types, tenant-scoped groups, multiple PDF uploads,
  private version access, per-version review/history, and scoped configuration
  drafts/publish/history.
- Private Development local storage and an S3 adapter. Tests exercise S3 only
  through an injected fake client; no live S3/Azure call or credential is used.
- No Run/job endpoint, job/outbox schema, Worker, OCR, AI, canonical invoice,
  XLSX, or integration to Platform/UI. Upload, review, and version creation
  never dispatch work.

The full route, permissions, DTO, schema, UAT, backup, and rollback details
are in [the v1.1 implementation guide](DOCUMENT_MANAGEMENT_V1_1.md) and
[implemented OpenAPI](openapi/document-management-v1.yaml).

## Future manual Run contract

`openapi/document-jobs-v1.yaml` is **design only**, not a current API
description. A future explicit manual Run must:

1. Target one exact tenant-owned immutable `DocumentVersionId` whose review
   status is `APPROVED`; approval itself is never a Run.
2. Authenticate the service key and signed Platform identity, authorize the
   actor, and derive tenant/actor only from verified claims.
3. Pin effective policy, processing profile, model, prompt, schema,
   validation, template, and mapping versions on the durable run record.
4. Scope idempotency by verified tenant, actor, and operation; return 409 for a
   mismatched fingerprint.
5. Commit job, initial transition, idempotency, audit, and outbox atomically
   before returning 202 with `Location`.
6. Use bounded retries and expiring leases; recover crashed workers by
   compare-and-set. Outbox/worker delivery is at least once. Exactly-once
   processing across DB, broker, AI, and storage is not claimed.

## Evidence and gate status

Local Release build and targeted identity, authorization, SQLite repository,
review/configuration, and local/mock-storage checks are run during this
implementation; exact full-suite/architecture results and final changed-file
checks are recorded in `VALIDATION_REPORT.md`. Tests use generated synthetic
content and ephemeral SQLite files only. Manual use of supplied documents
remains owner-controlled and is not an automated pass.

The latest pre-final GitHub KLOP CORE CI run inspected is
[46704609314](https://github.com/arpermana-klopdev/new-klop-apps/actions/runs/46704609314):
`action_required`, zero jobs. GitHub returned no failed jobs/logs, so this is
not evidence of a CI test pass or a code failure. Report this remote status
separately from local test results. No merge, deployment, SQL Server
execution, or live-cloud test is authorized.
