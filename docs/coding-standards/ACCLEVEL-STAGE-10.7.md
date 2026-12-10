# AccLevel stage 10.7 — release decision and operator acceptance

**Decision on 2026-12-10: HOLD merge and production release.** The branch has source and automated evidence, including the corrected shared order card and an isolated Release publish. Close the restored-database grant review, authenticated staging acceptance, rollback rehearsal and approved-file manifest before approving the candidate. A green build or an intake CI run does not close these gates.

## Comparison with main

Comparison baseline `cd1f1605fa86f189037de23ea5855f54e1d5b046`; intake AccLevel `84935f2127ba0e7859b618bde0662015e2e0b6ba`. At intake the branch was 737 commits ahead, zero behind, with 749 changed files (239 added, 23 removed, 487 modified). The review incorporated remote commits through `cd44d423`; `a915e829` applies the local order-card correction on top of that baseline. The local branch is 745 commits ahead of main and zero behind at this checkpoint, including the four local commits. Use `git diff --name-status <approved-main-SHA> <approved-AccLevel-SHA>` to record the exact final comparison when signing off.

The final application/test revision `b33f1e74` passed 26 frontend tests and Release publish. The C# sources were identical to the preceding verified revision that passed 59 selected non-tax access/security/SQL tests, 4 decimal tests and 7 cashier/payment tests. The supplementary SQL guard in `d90c782f` passed its isolated LocalDB tests. The newest observed remote commit `9a036507` arrived after the fixed tested baseline. Its combined factor loading and refresh changes need to be integrated and tested against the release candidate. GitHub CI for the local commits awaits a push. [Stage 10.5 evidence](ACCLEVEL-STAGE-10.5.md)

| Area | Approved differences and compatibility evidence |
| --- | --- |
| Authorization and identity | Identity role memberships remain containers for role grants. The catalog evaluates active permissions, exact record Scope, personal allow/deny, Conditions and Dependencies across direct, batch and SQL paths. Explicit deny takes precedence; user overrides replace inherited role scope for the permission. Effective access requires active definitions. Most modules deny by default until the required keys and grants exist. Existing customer/public and internal audience rules remain applicable independently. |
| Cartable and pre-factor presentation | Role workspaces and obsolete partials have been replaced by module queues. The shared pre-factor card and scoped actions are reused across list hosts. Legacy tab bookmarks resolve through the existing navigation aliases for supported modules; URLs still respect current access. The old financial-admin waiting pane contained no workflow. |
| Finance and Sepidar | Separate permissions cover approval, payment types, exports, transfers, destinations and reversals. Main behavior for amounts, balance and settlement has automated cross-branch coverage; production data and both real connectors require acceptance. Scope-filtered lists, totals, and Excel may intentionally return fewer rows. |
| Operational access | Exact parent/record checks for private attachments, notification delivery and real-time routes, dashboard/report aggregates, and related document reads. Tests cover branches, source markup and isolated handlers. Validate actual role changes across active browser sessions and reverse proxies. |
| Data and deployment | User catalog, role/override rules, scopes and history live in `UserContextDb`; CRM records stay in `CRMContextDb`. The release order, reviewed seed alternatives, schema/data risks, production configuration and rollback are described in [stage 10.6](ACCLEVEL-STAGE-10.6.md). |

The 93 decisions in `PREFACTOR-CARD-DECISIONS.md` continue to govern the shared card. Stage 7 and early Deployment notes describe their historical rollout baselines, including old temporary feature switches and role-based paths. Use the current checkpoint, current source and stage 10.6 sequence for release. The overdue permission bootstrap now stops when an initial scope-only copy would discard conditions or rules.

## System administrator acceptance checklist

Record candidate SHA, both database restore points, browser and viewport, test user and synthetic record IDs, expected and actual output, and pass/fail. Compare equivalent business scenarios with pinned main. For access cases also capture direct-route denial, absence of the action or unauthorized row in server-rendered and dynamically inserted HTML, and whether state/queues remained unchanged after denial.

| Check | Scenario and expected evidence | Status |
| --- | --- | --- |
| Identity and privilege | Login/logout and expiry for employee, portal user, multi-role user, roleless explicit allow and completely ungranted user. Exercise Own, All, selected and excluded owners with matching/nonmatching conditions, dependencies and explicit deny. Remove a grant mid-session and verify HTML, AJAX, direct requests and SignalR. | Pending |
| Cartable, navigation and layout | Land on each authorized module, verify counters and paging against the same filters, missing tabs for denied views, saved deep links and previous tabs, direct AJAX behavior, mobile/desktop RTL layouts, focus and repeated modal open/close. | Pending |
| Customers and deals | Search and scope, create/edit/delete/restore, phonebook and overdue flows, aggregate and related-document access, duplicate and assigned/unassigned records. | Pending |
| Pre-factor lifecycle | Run stages 0–7 for allowed and denied users; assignment, approval, rejection, return and resend with approved workflow. Compare the shared card on standalone and module lists, customer/deal views and related production/financial dialogs. Check download and print, deleted-eye exception and attachment permissions. | Pending |
| Finance and reporting | Compare approved decimal/tax/discount/partial-payment totals and remaining balance. Exercise source and destination accounting, all four payment-method view keys, cheque receive/pay/transfer/settle/reverse, active and historical bank accounts, cashier and group request/payment workflows, filtered Excel, dashboard widgets and financial/sales reports. Include empty, stale and directly denied paths. | Pending |
| Supply/warehouse/production | Cost and supplier permissions, pending and completed allocations, orders with and without accessible linked records, related request counts, locked production orders, stock movement and QC. Reconcile one complete request-to-movement cycle. | Pending |
| External services | Select each test Sepidar, confirm mapping and document IDs with expected read/transfer, reconcile retry and partial failure. Use isolated destinations/recipients for SMS, Push, PBX and SignalR. Confirm a denied user receives no authorized-content payload. | Pending |
| Attachments and restore | Verify permitted and forbidden URL access, expired login, stale identifiers, accepted-pre-factor attachments, uploads and authorized recycle-bin restore. Confirm application and IIS deliver private files through the expected authorization. | Pending |
| IIS and rollback | Verify a regular Release artifact on the target staging pool with production-equivalent switches and test endpoints. Test document PDF/image renderer, websocket connection, pool recycle, logged timeout/error handling, then restore both database backups and files together and validate the prior application. | Pending |

## Release sign-off checklist

- [ ] Attach current CI for the approved code SHA, or record identical source/tree verification for documentation-only follow-ups. Recheck divergence from main when scheduling the release.
- [ ] Obtain the authoritative Customer/Deal setup and written approval for the final effective role and per-user access delta, including Attachment and the four Accountancy payment-view grants. Rehearse all selected SQL on a restored environment with real schema and masked or synthetic data.
- [ ] Close all pending staging rows or record explicit operator acceptance and rationale. Resolve the inherited QC contact-history deletion exception with the product owner before certifying the soft-delete policy.
- [ ] Approve the application artifact manifest, upload data source, Production configuration and IIS validation, scheduled downtime, backup/restore test, rollback responsibilities and recovery objectives.
- [ ] Record the existing Identity dependency advisory disposition and the previously agreed security deferrals. Obtain separate authorization to merge and deploy.

## Open risks and deferrals

- Existing role and data semantics can differ on the actual database. Missing Customer/Deal bootstrap, mixed grant histories, one-time permission splits, and the absence of automatic Accountancy payment-view or Attachment grants can create lockouts or unintended expansions if defaults are applied without a review.
- Rollback must recover dropped historical values and coordinated CRM/User data plus files. An internal restore does not undo external delivery or Sepidar side effects. Existing tracked uploads must be kept out of a generic application artifact distributed across environments. The output scan locates them; the deployable file manifest is still pending.
- Dedicated taxpayer-system acceptance stays deferred while the module is unused. Non-tax access, security and financial fixtures in `CRM.Taxation.Tests` are in scope. SQL indexing, Query Store and production performance measurement remain deferred. `scripts/diagnostics/CartablePerformanceInventory.sql` remains a future diagnostic.
- Previous accepted deferrals remain open: HTML rendering of notices/task descriptions, public SMS-link transition, push subscription lifetime/logout, stored HTML and raw-SQL review, and deployment credential handling. This report does not count them as remediated.
