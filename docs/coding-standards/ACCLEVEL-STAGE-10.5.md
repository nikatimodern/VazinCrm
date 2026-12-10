# AccLevel stage 10.5 — integration and regression acceptance

## Continuation evidence (2026-12-10)

- The remote `AccLevel` head at intake was `84935f2127ba0e7859b618bde0662015e2e0b6ba`, one commit beyond `3a53d566f8e1921b2bf59868fe306057245515e7`. The extra commit changes two workflow labels and expands the invoice list dialog. The worktree also contains a pre-existing untracked upload. It is outside this review and excluded from the release verification checkout.
- `github/main` is still `cd1f1605fa86f189037de23ea5855f54e1d5b046`. Intake `AccLevel` is 737 ahead, zero behind, with 749 changed files. [Access #266](https://github.com/nikatimodern/VazinCrm/actions/runs/48500873178) and [cross-branch #2](https://github.com/nikatimodern/VazinCrm/actions/runs/48500873341) passed on `3a53d566`. [Access #267](https://github.com/nikatimodern/VazinCrm/actions/runs/48503624749) and both entries in [cross-branch #3](https://github.com/nikatimodern/VazinCrm/actions/runs/48503624933) passed at intake HEAD. These runs precede the local order-card correction.
- During the review the remote advanced through `69b40737` (keep the status filter in the paged pre-factor query) and `c6965ced` (share list/export options independently of card presentation). The local card fix was rebased onto both as `2215f112`. [Access #269](https://github.com/nikatimodern/VazinCrm/actions/runs/48504223333) and [cross-branch #5](https://github.com/nikatimodern/VazinCrm/actions/runs/48504223228) passed at `c6965ced`. Keep staging verification of combined status, approval, search and page filters versus Excel, including both card presentation contexts.
- Order board, Deal and the shared pre-factor order modal use the same order-card partial. Its linked pre-factor and customer buttons now use exact, batched `View` checks. Authorized order snapshot values still render as plain text when the linked record is unavailable. The request-amount list and badge use only visible linked requests, including on the regular order board. The linked endpoints retain independent exact record checks.
- `node --test tests/frontend/*.test.cjs`: 25 passed, zero failures or skips. This includes the new Razor source regression. The solution and Razor compile succeeded using `--artifacts-path` outside the worktree, with zero errors and 153 warnings on the first successful incremental build. The initial local in-place build hit a DLL lock. Decimal precision passed 4/4 and cashier/payment tracking passed 7/7. The access catalog console reported 404 passed checks. The Onion direct reference and coding-standards structural checks passed. The role inventory reports 50 candidate lines and does not establish exact runtime behavior.
- The pre-rebase local build passed all 58 non-tax test cases selected by the three `CRM.Taxation.Tests` filters in the access CI workflow (11 minutes 46 seconds, zero skipped), using the two disposable LocalDB instances. After the rebase, the full solution/Razor build passed with zero errors and 322 warnings. The new LocalDB test passed on the integrated revision and verified both factor-status choices, omission of another owner's factor and pre-factor, stable 50-row pagination and full Excel results under the same filter. An earlier repeat build targeting the running testhost's output hit a locked DLL. A fresh artifact directory resolved it.
- The final integrated application and tests in `8be3a6a1` passed the same three non-tax filters together (59 passed, zero failed or skipped; 6 minutes 27 seconds). `CRM.DecimalPrecision.Tests` and `CRM.CashierBalance.Tests` passed again (4 and 7 respectively). The later SQL guard was tested separately in the [stage 10.6 rehearsal](ACCLEVEL-STAGE-10.6.md).
- The release-notes console and mocked browser suites reported 58 passing checks. The fixture injects an acknowledgement failure to verify retry behavior. It does not exercise an authenticated CRM installation.
- The final remote review baseline includes the combined toolbar and list interactions in `9fd4535d` and `cd44d423`. The Razor build and focused LocalDB filter/export regression passed after `9fd4535d`. After `cd44d423`, the C# source diff was empty, the full frontend suite passed (26 tests), and the Release publish file scan and changed client asset hash checks passed. [Access #270](https://github.com/nikatimodern/VazinCrm/actions/runs/48507841866) and [cross-branch #6](https://github.com/nikatimodern/VazinCrm/actions/runs/48507841773) passed on `9fd4535d`. [Access #271](https://github.com/nikatimodern/VazinCrm/actions/runs/48508813993) and [cross-branch #7](https://github.com/nikatimodern/VazinCrm/actions/runs/48508813947) were in progress on `cd44d423` at the last review. The later remote change `9a036507` is outside the fixed tested revision and has its own pending [access](https://github.com/nikatimodern/VazinCrm/actions/runs/48508956240) and [cross-branch](https://github.com/nikatimodern/VazinCrm/actions/runs/48508956202) checks.

## Source and automated coverage boundaries

| Area | Evidence and remaining verification |
| --- | --- |
| Identity and catalog | Access snapshots, mutation authorization, role/user precedence, own and selected records, conditions and dependency graph are covered by the focused access fixtures and structural checks. Authenticated IIS sessions and live grant invalidation need staging. |
| Cartable and routes | Legacy tab/subtab aliases are parsed at navigation; current producers use module IDs. Node tests cover denied/unmounted tabs, refresh, request sequencing and paging. The old financial-admin pane only displayed a waiting image on main. Verify real bookmarks, browser back/forward and notification deep links. |
| Customers, deals, pre-factors | Followed related pre-factor requests through `GetRelatedPreFactorsQuery` and the shared card feed, with separate parent and document checks. Historical `Factor/PreviewPfactor` has no matching view or caller; the used `PreviewPfactorPrint` route remains. Verify shared card contents and actions with distinct grants on every host. |
| Invoices, cheques, transfer, account balances | Existing fixtures cover payment-scope intersection, exact approval keys, settlement, transfer queue counters, decimal arithmetic and cashier ledger. Verify all real transitions, reversals, active/historical account selection, financial totals and Excel with synthetic staging rows. |
| Requests, supply, production and warehouse | Scoped request pagination, group selection, parent warehouse rules, related-order guards and supply queries have automated evidence. Verify physical stock and workflow transitions, uploads, approval and batch payment on staged data. |
| Sepidar, reports and dashboard | Bounded mapped/direct Sepidar lookups and report access entry points have fixture evidence. Both external destinations, report exports, permissions on indirect totals and dashboards still require staging. |
| Notifications, attachments and recycle bin | Focused fixtures cover Push subscription safeguards, queued SMS eligibility, attachment rules and mutation metadata. Verify delivery through test-only providers, real hub revalidation, private file responses and restoration of authorized records. Preserve the earlier HTML-rendering decision. |
| Soft delete | Source comparison retains the documented deleted pre-factor and recycle-bin paths. Inherited QC history also has a separately scoped delete/restore workflow using `IgnoreQueryFilters`; review it with the operator against the current allowed-exception list before sign-off. |

Manual integration acceptance remains open across the scenario matrix below. Automated success authorizes preparing the release review; it does not close stage 10.5.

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
