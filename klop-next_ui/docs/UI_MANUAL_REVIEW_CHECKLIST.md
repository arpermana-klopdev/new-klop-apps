# UI Manual Review Preparation Checklist

This checklist is for a future manual review. It has not been executed; no functional testing result is implied.

## Navigation and account scope

- [ ] Sign in and verify the Platform Overview route.
- [ ] Open My Workspace and confirm its tenant list matches the account-scoped My Tenants page.
- [ ] Open a tenant workspace and verify its members/documents links retain the selected tenant context.
- [ ] Confirm global Tenant Management remains distinct from My Tenants.
- [ ] Confirm Global User Management remains distinct from tenant membership management.
- [ ] Verify unknown routes show the not-found page.

## Supported API-backed workflows

- [ ] Verify loading, empty, retry, and API error states for My Tenants.
- [ ] Verify profile values reflect the signed-in API profile and theme preference.
- [ ] Verify registration, role-permission, legal-document, configuration, and notification screens only display authorized API data.
- [ ] Verify denied or failed permission discovery does not reveal protected actions.

## Explicitly unavailable integrations

- [ ] Confirm global tenant, user, and administrator screens explain their missing API contracts and show no fabricated records.
- [ ] Confirm document routes explain that the Platform gateway is missing and do not call Core directly.
- [ ] Confirm no OCR, AI, job, audit, security, or personal notification values appear as production data without supported APIs.

## Responsive and accessibility review

- [ ] Review desktop, tablet, and narrow mobile widths.
- [ ] Check keyboard navigation, focus visibility, labels, dialog focus handling, and screen-reader status/error announcements.
- [ ] Confirm tables and card layouts remain usable without horizontal page overflow.

No manual review or functional test was performed as part of this preparation document.
