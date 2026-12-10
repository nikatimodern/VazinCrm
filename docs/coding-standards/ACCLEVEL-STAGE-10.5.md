# AccLevel stage 10.5 — integration and regression acceptance

## Baseline

- Main: `cd1f1605fa86f189037de23ea5855f54e1d5b046` (merge base, zero commits behind).
- AccLevel starting revision: `07117393a50a7354dc4c494684224d978ed81ff2`.
- Complete non-truncated Git tree comparison: 237 added, 23 removed, 487 modified files (747 total), 734 commits ahead.
- Existing removed files are the retired role-specific cartable CQRS/views/models, old access helpers, and replaced customer pre-factor query. No assumption that absence of a file alone proves parity.
- The independent comparison workflow pins main to this exact baseline and tests the triggering AccLevel commit. Update the baseline explicitly if main advances. Both run on independent ephemeral Windows runners; no production connection or real external submission. Candidate access-policy SQL checks run separately in the existing access-catalog workflow against disposable LocalDB databases. All test outcomes, including failures and skips, must be reviewed. A failed baseline is not automatically an acceptable candidate failure.

## Automated acceptance

| Area | Evidence to collect |
| --- | --- |
| Build and Razor | Full solution builds on both revisions |
| Existing financial arithmetic | DecimalPrecision and CashierBalance projects, all tests |
| Taxation | Deferred at the user's direction (2026-12-10); module is not currently used. Dedicated taxation SQL, HTTP and unit tests are not stage 10.5 acceptance gates. Preserve the test source and production module. |
| Access and workflow | Existing candidate access CI, including scoped SQL, denied grants, soft-delete, pre-factor cards, cheque and request queues. Keep its explicit non-tax test filters even though these tests reside in CRM.Taxation.Tests and share LocalDB fixtures. The pinned main baseline contains only taxation-specific tests in that project, so no additional cross-branch run of that project is necessary. |
| Release notes | Existing console and mocked browser checks on both revisions |
| Frontend | Existing candidate Node tests; live-access and cartable regression guards |
| Publish | Existing candidate Release publish isolation |
| Changed routes | Verify known module-route replacements and legacy inbound aliases with affected pages |

## Manual integration checklist (not yet executed)

Run against a disposable/staging installation with synthetic customers and records. Compare intended behavior on main and AccLevel using equivalent effective grants; the new module structure and exact catalog grants are intentional differences, not regressions.

| Flow | Acceptance |
| --- | --- |
| Identity and access | Login/logout, multiple roles, roleless explicit grants, own/all/selected scopes, deny, live grant revocation and no inaccessible actions rendered |
| Customers and deals | Search/filter, create/edit, customer/deal documents, follow-up, attachments, permitted delete/restore |
| Pre-factors | Stages 0–7, assignment, approval/rejection/return, resends, validity, cards on customer/deal/cartable, invoices, statements, production orders, deleted-eye exception |
| Invoices and finance | Issue invoice including missing supply price, decimal weight, exact payment type View/Approve grants, totals, cash/cheque/credit/barter, transfer/settlement/reversal, Excel |
| Requests and cashier | Register/approve/dispatch/pay, batch selection across pages, destination account registration, inactive bank accounts, overdraft, balance |
| Supply and warehouse | Supply price, purchase draft, allocation, production order, inventory movement, QC and access controls |
| Integrations | Both Sepidar connectors (read-only fixture or staging), mappings, external failure handling, SMS/push notifications with test recipients only, SignalR live counts |
| Reports and dashboard | Financial/sales reports, filters, totals, allowed exports, user-specific visibility |
| Other existing features | Release notes, chat, PBX, profile image, private attachments, recycle bin |
| UI | Desktop/mobile, modal flows, focus/search, pagination, legacy bookmarks and no console errors |

Do not apply indexes, enable Query Store, generate migrations, change production grants, or merge into main as part of this stage. Existing deferred security issues from stage 10.3 and production performance measurement from 10.4 remain documented. Stage 10.5 requires actual results and manual acceptance, not merely creation of this checklist.

## Scope decision — taxation deferred

The user explicitly excluded dedicated taxpayer-system (سامانه مؤدیان) validation from the current stage because it is not in use. The original unfiltered comparison run 48499025566 had a failed main taxation step and an unfinished candidate run at review time; do not treat these as passing results or as blockers for the revised, narrower acceptance scope. Preserve the separate filtered access-catalog and performance SQL gates. No taxation code or test files are deleted. Revisit dedicated taxation acceptance before enabling the module.
