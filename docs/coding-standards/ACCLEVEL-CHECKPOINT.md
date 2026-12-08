# AccLevel continuation checkpoint

Status as of 2026-12-05 (Tehran). Phase-two configuration and the follow-up changes below are in the AccLevel working tree. The acceptance counts are tracked in the [catalog inventory](ACCLEVEL-ACCESS-INVENTORY.md). Apply the User database migration to a disposable environment for simulation. Merge to `main` requires explicit user instruction.

## Current handoff — 2026-12-08

**Read this checkpoint first.** Stages 1–7 of the PreFactor card consolidation have implementation commits; stage 7 has received repeated user screenshot reviews and the last requested corrections. The next development stage is **8**, not 6 or 7. Stages 8–10 have not started. Do not equate implementation with full runtime acceptance: the user has not supplied exhaustive browser/SQL/performance acceptance.

Verified code baseline: [707550ff](https://github.com/nikatimodern/VazinCrm/commit/707550ff16122972ad7d2f87f14bf30cbf39080b). [Access catalog checks run 47842538868](https://github.com/nikatimodern/VazinCrm/actions/runs/47842538868) completed successfully (solution/Razor build, JavaScript syntax, frontend regression and access catalog checks). SQL integration tests, authenticated browser scenarios and measured SQL/HTTP/HTML performance remain open. This checkpoint supersedes earlier dated resume instructions about stages 6 and 7.

Read [93 decisions and roadmap](PREFACTOR-CARD-DECISIONS.md), [stage 7 final summary](PREFACTOR-CARD-STAGE-7.md), [consumer inventory](PREFACTOR-CARD-INVENTORY.md), AGENTS.md and applicable access/UI skills before further work. Recheck the branch HEAD and CI, and inspect live consumers rather than assume the inventory is still exhaustive.

- Stage 8: migrate remaining role-specific consumers one at a time to the existing shared card; general cartable, customer profile and deal modal already use it. Keep current tabs/filters while checking parity, modal hosts, permissions, refresh and performance per consumer. Do not redesign legacy partials or create another card implementation.
- Stage 9: module-oriented tabs, unified filters and counts. Final tab list needs user approval; do not assume all proposed tabs were approved.
- Stage 10: remove only proven-unused legacy code; preserve valuable security, behavioral and regression tests; final build, authorization, workflow and performance acceptance.
- Do not begin stage 8 without explicit instruction; no main merge, migration execution, automatic grant changes, or unrelated work. User will configure grants manually. Stage 5 migration is generated but not applied.

## What is already in place

- The existing catalog remains the source of effective grants, individual overrides and denials, and record Scope. The Domain owns contracts and rule definitions. SQL Infrastructure composes the queries. MVC and CQRS callers use the existing access service. A role can group grants or nominate candidates for a workflow. It never substitutes for an effective permission.
- `AllowedIdsAsync` and `AllowsEveryAsync` reuse the record policy for batch checks. SQL-backed permission checks were moved out of loops in report, sales, warehouse, audit, and other affected flows. Effective grants and derived rules stay within one request or short background operation. Record results are local to the evaluation.
- The prior report fixture with 50 synthetic audio reports measured 150 SQL authorization commands before batching and 3 afterwards. Median Razor render time with full access went from roughly 284 ms to 12 ms. These are isolated rendering results. The total HTTP timing difference between dashboard and report actions is still unmeasured.
- The hardening work added fresh actor authorization inside the grant write transaction. Voucher approval, delivery, edit, and deletion use the same transaction-owned lock per voucher. Sepidar deposit submission and link deletion recheck access after taking the lock and near the side effect. Pending mappings retain their reserved ID for recovery when the external outcome is unknown.
- Report and cash-group writes use the reusable freshness check near the write boundary. Protected notifications check effective permission and Scope for each source record. The affected automatic financial tasks and stored notifications check source access when read as well. CQRS entry revalidation is still in place.
- `ReleaseNote.ReadPublished` authorizes published history, popup and acknowledgement. The persisted baseline grant preserves access for existing and future authenticated accounts, including roleless users. Personal denial wins. The publication audience still restricts each note. `ReleaseNote.View` applies to administration.

## Conditions and Dependencies, phase one

The user approved a code-defined pilot with a path to database configuration later. No migration, settings UI, new permission keys, or change to public presentation was introduced for this phase.

- Data-only definitions describe the exact permission key, dependencies, condition target, input kind, values, and operators. The catalog binds these definitions to registered subject evaluators and typed SQL expressions and record links. Future UI can use condition descriptors to choose controls. Future storage should persist identifiers, operators, values, and links through the same evaluator.
- Dependency kinds include any effective Scope, full Scope, and a record dependency. Record dependencies can follow typed links across entities and multiple levels. The source still requires its own effective grant. Invalid keys, values, links, or cycles deny access.
- The shared registry applies rule definitions to capability checks and to single-record, batch, and SQL filtering paths. A capability check can indicate that eligible records may exist. Record conditions are evaluated on records and do not become proof of record access in a general capability result.
- The pilot uses `PreFactor.View` as a same-record prerequisite for changing the sales or supply expert. It also excludes records whose related deal is financially approved. `Dashboard.ViewReports` requires `Dashboard.View` and effective `Report.View`.
- External customer relationships constrain an existing `Customer.View`, `PreFactor.View`, or `Factor.View` grant to linked records. A relationship alone does not grant access. An explicit denial wins. Existing selected/excluded Scope constraints are retained.

Start with these files when resuming:

- [Domain rule definitions](../../01.Core/CRM.Core.Domain/AccessCatalog/Policies/PermissionRuleDefinition.cs)
- [Condition and dependency bindings](../../02.Infrastructures/CRM.Infrastructures.Sql/Generics.Infrastructures.Sql/AccessCatalog/Policies/PermissionRuleCatalog.cs)
- [Shared evaluator and record-query policy](../../02.Infrastructures/CRM.Infrastructures.Sql/Generics.Infrastructures.Sql/AccessCatalog/Policies/EntityPolicyRegistry.cs)
- [Focused SQL acceptance test](../../tests/CRM.Taxation.Tests/PermissionRulesSqlTests.cs)
- [Access-control skill](../../.agents/skills/crm-access-control/SKILL.md) and [repository instructions](../../AGENTS.md)

## Verification already completed

- The final phase-one solution build with Razor compilation passed with 0 errors and 190 warnings. The focused LocalDB acceptance test `PermissionRulesShareSqlScopeAndDenyInvalidDefinitions` passed. It covers the pilot, scope agreement across access paths, a cross-entity dependency chain, invalid definitions, and allowed, denied, and ungranted external-customer cases.
- The preceding hardening session passed its four targeted tests, including all three previously failing taxation HTTP tests. The HTTP fixture used real catalog services and isolated data, including a denied user with the legacy admin role. The fourth test covered a revoked grant administrator, recipient permission, and contention on the voucher transaction lock. Earlier taxation SQL coverage had 23 passing cases. The three HTTP failures from that run were addressed by the later targeted run.
- The Onion project-reference check, coding-standards structural check, skill validation, and `git diff --check` passed in the last implementation session. These checks do not substitute for end-to-end authorization acceptance.

## Phase two implementation checkpoint

The approved phase-two design preserves each assignment as a pair of Scope and conditions. An explicit personal grant replaces role grants and an explicit deny wins. Role grants are unioned only after each grant's own Scope and conditions are evaluated together. Conditions can inherit defaults, use a custom nonempty set, or omit optional conditions. Mandatory rules and general dependencies remain independent gates.

Migration `20261204000100_AddAssignmentConditions` adds nullable `ConditionSettings` to the existing User database role and personal grant tables. Null preserves existing InheritDefault behavior. Custom and None use bounded JSON containing only registered metadata values. The down migration refuses to discard stored settings. The existing permission inspector edits these settings on the exact assignment and renders input controls from Metadata. The built-in catalog exposes a shared account-type condition and the registered PreFactor record field. New field bindings must use typed expressions.

The registry evaluates eligible subject conditions on an immutable request snapshot, then unions Scope and record conditions together per assignment in SQL. View and mandatory dependencies are applied independently and are enforced in the exact-record, batch and list paths. Explicit personal denies/replacements keep precedence. Account-type conditions also apply to scope-only callers because the snapshot can evaluate them without a record. When a record condition is required, raw owner callers only see fully evaluable branches. A full-Scope operation cannot claim an unrestricted grant from a record-conditioned branch. An invalid configured comparison denies the affected branch. The PreFactor expert-reassignment business constraint remains mandatory, with its existing rule for documents without a linked deal.

The serializable single-grant and bulk-write transactions include fresh actor authority, revision checks, grant writes, selected owners and history. Snapshot and administration revisions include conditional grant state. History restore validates registered condition identifiers and restores condition state atomically. Access-change notifications are sent after commit.

Deal-related creation controls now use authorized server capabilities for the exact parent and linked customer. Menu and Cartable presence use central capability checks. The review classified the original 50 role candidates as catalog membership/administration, workflow assignment, audience selection, identity refresh, or inactive code. The extended JavaScript search found and removed live role-based conditions in Deal document actions and the order customer picker. Release Note audience and role-based candidate nomination remain unchanged. The audit is an inventory rather than an application-wide security proof.

### Verification of the earlier evaluator increment

- The full test project passed 165 tests with both LocalDB fixtures enabled, including the taxation HTTP cases. This run preceded the final role-scope resolver and grant-refresh cleanup. The final solution build with Razor compilation passed, followed by 6 focused authorization tests on its binaries.
- The focused tests cover mixed roles and personal precedence in the Domain, SQL agreement between single, batch, materialized and list decisions, mandatory and default group evaluation, invalid conditions or dependencies, external customer constraints, snapshot revocation, stale grant revisions, and rollback of a grant when history cannot be completed. None exercise stored `Custom` or `None` assignments.
- `git diff --check` and the direct Onion project-reference check passed. The role audit found 50 candidate lines. Treat the candidate list as review input for project-wide verification.

### Verification of persisted assignments

- The six focused access tests passed on LocalDB. They cover upgrading existing grant rows, saving conditions on both assignment kinds, condition metadata, subject and record checks, missing record values, explicit denial, personal replacement, multi-role Scope/condition pairing, View dependencies, snapshot invalidation, and rollback when grant history cannot be completed.
- The final build with Razor compilation passed with 0 errors and 293 warnings. The final focused LocalDB acceptance test passed with the migration downgrade guard, stored selected-owner exclusions, and authorization of Deal document actions.
- The final solution test run passed all 165 tests with both LocalDB fixtures enabled, including the taxation HTTP cases. No tests were skipped.
- The updated role audit lists 48 candidates after the removed legacy UI role readers and broader JavaScript pattern. The role-selected Release Note audience and role nominations for workflow and notifications use the existing product behavior. Review context when a later change adds a candidate.
- JavaScript syntax, coding-standards structure, direct Onion project references, and whitespace checks passed.
- A Chromium fixture passed Metadata editor value round-tripping, None serialization, and omission of denied Deal document controls. This fixture uses test responses and does not sign in to a deployed application.

## Resume priorities

1. **Before rollout, verify existing external customer grants in the intended environment using a read-only inventory.** Production grants were not verified. The consolidated script does not show customer-role `PreFactor.View` or `Factor.View` grants. Identify legitimate customers previously relying on the relationship-only path and plan the narrowest approved grants. Preserve explicit denials and exclusions. Do not restore an implicit relationship grant or a role gate.
2. Move remaining applicable mandatory rules and dependencies into shared definitions. Keep distinct prerequisites for general capability and exact record Scope. Use the catalog matrix below to trace and verify each remaining handler after migrating its rules.
3. Before adding record condition bindings to more modules, review warehouse scope helpers, background readers and other remaining owner-only paths. These paths can enforce subject conditions through the snapshot and fail closed for record-conditioned branches. Where a record binding supports the operation, move the caller to the exact record evaluator so eligible records are available. Deployment of the migration to the application's database and authenticated browser verification are separate acceptance steps.
4. Remaining runtime acceptance includes authenticated dashboard/report HTTP timing, the full warehouse stock movement flow, and real Sepidar validation in an authorized environment. The current voucher test proves lock serialization. Further revocation after the last check remains possible across databases. Do not claim atomicity across User, CRM, and Sepidar databases.

## Project-wide completion increment

- Deal overdue list, aggregate count, details, and follow-up use the registered record policy. The follow-up permission depends on ViewOverdue for the same record; status changes keep the ordinary Deal.View prerequisite. Related pre-factor, factor, report and deposit aggregates use their own record policies. Deal board permissions and suspended reassignment check exact records. Suspended reassignment is a POST and requires antiforgery. Follow-up submission also requires antiforgery and status options are created after the row authorization result.
- Customer reads, pagination, duplicate search, phonebook and linked lookups use the registered Customer policy directly. The card actions use batched record permissions. Cascade deletion checks Customer.Delete and the applicable pre-factor and invoice permissions inside the CQRS transaction. The mobile lookup returns only an authorized match.
- Quality control intersects the existing QC restriction with the registered Customer, Deal and Factor record policies. Carizo card capabilities and participant disclosure use the record evaluator. A group status change now requires exact permissions on every affected task rather than extending an Own grant to the group.
- [Catalog inventory](ACCLEVEL-ACCESS-INVENTORY.md) covers the 48 entities and 285 keys declared by registration, bootstrap prerequisites, and supplementary split scripts. Literal references help prioritize scenario review; they do not establish deployment, behavior or acceptance.
- Release Note SelectedRoles is an actual publication visibility restriction. Administration already uses catalog grants. The approved publication audience contract was preserved pending a separate transition for existing notes.

### Migration rehearsal

- Review and verify the preceding UserConnection migrations through `20261125000400_RegisterRemainingAccessCatalog` on a restored test database.
- Review the supplemental permission registration and split previews against the restored database. Apply any approved legacy grant copies before the assignment-condition schema. Historical copy scripts stop after that schema is installed because they only copy Scope.
- Review [AccLevel_AssignmentConditions.sql](../../03.EndPoints/CRM.EndPoint.FrontEnd/Deployment/AccLevel_AssignmentConditions.sql). The default mode checks the schema and prints pending or installed status. The EF migration and the SQL script are alternative ways to apply the same schema change. Use only one. The script records the EF migration and rejects a partial schema or inconsistent history.
- The deployment script passed preview, application, repeat application, and legacy-grant preservation on an isolated LocalDB database. The test did not use an operational database. Before release, rehearse rollback without configured conditions and confirm the application and schema are deployed in a compatible order.
- All five historical grant-copy scripts passed the preview and refusal checks after the assignment-condition schema was present.
- Run the role, personal override, explicit denial, record-scope and condition scenarios through direct endpoints and an authenticated browser for each target environment. Capture whole-request timings and SQL command counts for dashboard reports and large tables. Verify the branch's Warehouse and Sepidar acceptance checks independently.

On a restored test User database, run the script's preview and verify its target database and pending version. Rehearse the approved migration against that copy, then use preview again to verify the installed version.

```powershell
sqlcmd -S '<TEST_SQL_SERVER>' -d '<RESTORED_USER_DATABASE>' -E -b -i '03.EndPoints/CRM.EndPoint.FrontEnd/Deployment/AccLevel_AssignmentConditions.sql'
$env:VAZIN_TAX_LOCALDB_TESTS = '1'
$env:VAZIN_ACCESS_LOCALDB_TESTS = '1'
dotnet build VazinProject.sln --no-restore -p:MvcRazorCompileOnBuild=true
dotnet test VazinProject.sln --no-build
```

Use the restored data and separate authenticated test users for rollout acceptance:

1. Seed records inside and outside each assignment's Scope, with passing and failing condition values. Include a user with two intersecting role assignments, a personal replacement, an explicit deny, an ungranted user, and an external customer with linked and unlinked records.
2. Verify list rows and counts, pagination, direct record and attachment requests, AJAX, exports, and bulk actions against the same expected record IDs. Inspect initial and dynamic HTML for denied actions. Include allowed operations for a user with different role membership and denied operations for a user retaining a legacy privileged role.
3. Keep the affected user's session open while changing and restoring a grant. Inspect history and refresh behavior, retry a stale admin edit, and verify direct and batch writes respect the current grant and record state.
4. Record authenticated dashboard and large-list request times and SQL command counts on the restored dataset. Exercise warehouse movements and authorized Sepidar flows against disposable integration data. Attach this evidence to the entity inventory before release.

### Verification in this increment

- The first increment's four LocalDB tests passed, including conditional overdue reads, counts, follow-up, and hidden related totals.
- Both final targeted LocalDB tests passed for conditional Customer pagination and cascade deletion, and for exact Carizo group status and card capabilities.
- The final solution build with Razor compilation passed with 0 errors and 293 warnings. The Chromium fixture verified that overdue status choices are absent when the record permission is denied and removed when switching records. The browser test uses a fixture rather than an authenticated deployment.
- The final solution test run with both LocalDB fixtures enabled passed 168 tests, with 0 failures and 0 skips. The test runner reported 8 minutes and 27 seconds. Runtime scenarios outside the test suite remain open.
- Coding-standards structure, direct Onion project references, JavaScript syntax for the changed Deal script, and whitespace checks passed. The role audit still reports 48 candidates for semantic review.

## Stored permission defaults and dependency management

- The existing permission inspector can edit optional defaults and dependencies. Default groups can inherit the built-in defaults, replace them with a nonempty configured set, or explicitly clear them. Typed condition and relationship choices come from the shared registry. Built-in mandatory conditions and dependencies remain in effect.
- `AccessPermissions.RuleSettings` is a bounded nullable document on the owning permission. The same request snapshot now carries persisted definitions through capability, exact record, batch and SQL checks. A configured dependency with malformed data, an unknown endpoint, an unregistered link, or a cycle denies. The administration write validates the graph, including implicit View and registered related-record inputs, under a serializable User transaction.
- Rule writes compare a catalog revision, preserve assignments, capture before/after history in the same transaction, and recheck administration authority before commit. The editor shows potentially affected grant holders and dependent permissions. After commit the existing notifier targets the affected user set. The shared rule revision invalidates stale in-flight authority even when raw Scope is unchanged. History restore validates the target graph and checks post-restore administration authority before committing.
- The Warehouse destination check evaluates exact Warehouse View and compatible action branches for the proposed destination. Persisted WarehouseProduct, WarehouseVoucher and WarehouseTransaction checks use exact parent, product and voucher policies. A destination by itself cannot satisfy an operation's condition on a child record that does not exist yet. Dashboard owner-filtered widgets use eligible branches and check general dependencies. The Sepidar mapping workspace uses the central full-View checks.
- The overdue-deal page decides whether to render the creator filter through an authorized SQL EXISTS query. It shares the overdue base predicate with list and detail queries. No frontend or service caller directly reads effective raw Scope. Internal owner/scope projections still need the exact evaluator wherever a persisted record is available.
- The shared pre-factor cards prepare View and operation decisions by batch. The registry uses its existing materialized fast path when trusted loaded rows need no SQL-backed rule, and queries record-conditioned decisions in bounded batches. The card actions and factor count partials consume the same authorized results for Cartable, Deal and Customer presentation.
- Customer approval pushes carry an exact Customer record source. The push worker authorizes every current producer through catalog sources or a generic workspace capability. Chat and Carizo recipient checks and the Chat SMS reminder use the shared evaluator. The unread Email count uses the current authenticated subject and the central Email.View permission before source-record filtering. Carizo's separate `TaskChanged` SignalR broadcast still carries a record ID and requires a follow-up that preserves card refresh when access was removed.
- The Release Notes administrator omits the draft editor when both Create and Edit are denied. Publish, archive and delete use their existing independent catalog capabilities. Public publication and SelectedRoles behavior remain unchanged.
- Apply the assignment-condition migration first, then `20261204000200_AddPermissionRules`. Use the EF migration or the corresponding [preview-first deployment script](../../03.EndPoints/CRM.EndPoint.FrontEnd/Deployment/AccLevel_PermissionRules.sql), once per target. The down migration refuses to discard configured rules. No operational database change was made.

The focused LocalDB runs passed stored graph authorization, stale revisions, history restore, grant preservation, and Warehouse parent conditions. The final solution build with Razor compilation passed with zero errors. The full compilation of the changed FrontEnd and dependencies reported 293 warnings with none in the changed rule, warehouse, notification or card files reviewed above. The final solution run with both LocalDB fixtures enabled passed 170 tests, with 0 failures and 0 skips. The xUnit runner recorded 9 minutes and 30 seconds. The isolated deployment script passed preview, application, repeat application and grant preservation. The Metadata editor round-trip passed in Chrome using fixture responses.

A separate Chrome fixture signed into a loopback Kestrel host using disposable accounts. It exercised the real AccessCatalogAdmin MVC endpoints, antiforgery, serializable repository, Razor partial and LocalDB. It verified a roleless granted manager, an explicitly denied legacy-role user, the anonymous challenge, missing-token rejection, successful save, stale-revision conflict, targeted refresh recipients, and revocation without closing the browser session. The management editor was absent in actual rendered HTML for both explicit denial and live revocation. The fixture authenticates via its own cookie entry point and does not stand up production login or SignalR delivery.

The AccessCatalog console suite passed 63 checks. The Release Notes console suite passed 38 checks and its browser suite passed 16 checks, including read-only administration, popup lifecycle, and presentation regressions. The final reference and coding-standards checks passed. The broadened role scanner reports 58 candidates, including the original 48 plus three role-claim reads and seven SignalR audience sites.

An isolated LocalDB notification fixture passed five checks on the latest service binaries. It verified a queued reminder only for the recipient with the transitive Chat grant, unchanged reminder state for the denied recipient, a correct unread Email count under configured dependencies, denial for a mismatched user ID, and denial when a transitive prerequisite is missing. The capture queue sent no SMS or push messages.

### LocalDB performance measurement

Each sample used a new request-scoped authorization service and a warm model/database connection pool. Three timed repeats followed one discarded warm-up per condition and size. An EF command interceptor counted Identity and CRM SELECTs. The timing includes repository reads and the batched Edit/Delete queries, and excludes HTTP, Razor rendering, browser work and external systems. The fixture used 600 synthetic records and compared no configured dependency with an AnyScope prerequisite on Customer.View.

| Read path | Rows returned | Identity + CRM SELECTs in each sample | Elapsed range across both configurations |
| --- | ---: | ---: | ---: |
| Dashboard reports | 25 | 7 + 3 | 24–33 ms |
| Dashboard reports | 150 | 7 + 3 | 43–51 ms |
| Dashboard reports | 500 | 7 + 3 | 95–122 ms |
| Cartable pre-factors | 50 | 6 + 3 | 31–40 ms |
| Cartable pre-factors | 600 | 6 + 3 | 166–231 ms |

The authenticated loopback fixture also exercised the real `Dashboard/GetDashboardReports` MVC route, CQRS dispatcher, Report repository, Razor render, and JSON response. A user with the legacy role and no effective widget grant received 403. With a configured subject rule, the route used 11 SELECTs per request at every size. End-to-end samples measured 73–92 ms for 25 rows, 99–161 ms for 150 rows, and 289–301 ms for 500 rows.

The real `Cartable/PreFactorAcceptedPartial` endpoint was measured before and after the shared card batching. The fixture used a stored record condition on PreFactor.View, including the actual Razor cards, all usual local pre-factor detail enrichment, and browser JSON reads. Sepidar was disabled in the disposable database. For 50 cards the count fell from 667 to 28 SELECTs and elapsed time from 1,305–1,324 ms to 206–211 ms. For 600 cards the count fell from 7,817 to 28 SELECTs and elapsed time from 17.76–22.70 s to 2.20–2.44 s. Two timed repeats followed one discarded warm-up. Row counts matched and the denied user's direct request returned 403 in both versions. Target-environment timings and Sepidar-dependent flows remain open.

A separate mixed-record Cartable browser fixture confirmed that a condition-denied pre-factor was missing from both the count and server-rendered HTML, and that only the workflow-eligible visible row contained its Edit action.

Catalog-wide endpoint and UI acceptance, remaining owner-only paths, system actors, and operational environment verification are still open. Keep the branch out of main until these gates are accepted.

## 2026-12-05 operational follow-up

- Carizo publishes a data-free `TaskChanged` invalidation. The client reloads open task lists through authorized queries, including after a task becomes invisible. The targeted card endpoint authorizes the exact requested task before resolving its group. A denied or missing task cannot lead to a visible sibling through the endpoint. Cartable badge invalidation also carries no record data and no longer relies on SignalR role groups. Chat read and delete updates recheck the other participant's effective Chat access.
- The reminder job checks due Carizo records in one batch per recipient and marks only authorized reminders as delivered. Assignment notifications check the saved task and attach its source to the push queue so the worker can recheck at delivery. The incoming Asterisk call evaluates the verified destination through the proposed-record policy before disclosing the caller number. The live PBX transport and call lifecycle still require target verification.
- Warehouse issue options and voucher creation evaluate a server-built proposed record through the registered policy. The evaluator combines each Scope with its own assignment conditions, applies mandatory conditions and traverses general, same-proposal and linked record dependencies. The Warehouse binding checks the exact destination and all selected products. The write repeats the authorization using actual quantities and the initial status inside the stock transaction. Other create paths need individual review before enabling conditions on proposed fields.
- Standalone Sepidar invoice lookup still uses `Factor.ViewExternal`. Its local CRM mappings and parent IDs now use exact `Factor.View`. CRM customer and quote filters require access to the specific local record. Sepidar source behavior and cross-database recovery require a sandbox connection.
- Apply `20261205000100_RegisterPublishedReleaseNotesAccess` after the permission-rules migration, using EF or the [preview-first UserConnection script](../../03.EndPoints/CRM.EndPoint.FrontEnd/Deployment/AccLevel_PublishedReleaseNotes.sql). Run the script with the default `@Apply = 0` on a restored User database and verify the database name and prerequisites before running with `@Apply = 1`. Repeating it should report `Already installed`. The LocalDB fixture passed preview, application, replay and preservation of the administrative View grant. Catalog bootstrap remains separate. No operational database change was made.
- The role scanner reports 49 candidates after the seven SignalR role audiences and two Hub role-claim reads were removed. The remaining candidates include grant membership and administration, role-claim synchronization, publication audience restrictions, and role-based candidate nomination. No fixed-role endpoint gate surfaced in the scanner or the explicit role-authorization search. Indirect runtime acceptance remains open.
- An authenticated loopback MVC fixture against disposable User and CRM databases passed eight checks for the real Release Notes endpoints. It exercised the anonymous challenge, roleless read, SelectedRoles, explicit deny, mandatory antiforgery, acknowledgement, unseen filtering and revocation without changing the cookie. The Chrome fixture also checked that denied public readers receive no publication controls and make no popup request.
- The same disposable-database approach passed 13 HTTP checks on real Warehouse endpoints. It covered exact product selection, direct creation and mixed/forged destination denial, no writes on denial, canonical initial state, same-cookie revocation, concurrent approval/delivery, one stock movement and no rollback of the delivered status.
- A loopback SignalR WebSocket and real Carizo MVC fixture passed six checks. It verified a visible card and list, the real no-argument `TaskChanged` event, same-cookie refusal of the now-denied shared task ID, and a refreshed list that kept the visible sibling and removed the denied card. A fixture renderer emitted record IDs for assertions. Browser behavior in the complete workspace remains a separate acceptance check.
- A synthetic local invoice view exercised the real Cartable repository across three cases. It verified an authorized CRM mapping, independent external search without a denied local parent link, and denial of CRM-derived customer and quote filters. No request reached a live Sepidar installation.
- The final solution build with Razor compilation passed. The full solution run with both LocalDB fixtures enabled passed 171 tests with no failures or skips. The Access Catalog and Release Notes console suites passed 63 and 38 checks respectively. Chrome passed 18 Release Notes checks. Direct Onion references, repository coding structure, changed JavaScript syntax and diff whitespace checks passed.
- Full operational acceptance remains 0/48 entities and 0/285 baseline keys. Open development work includes remaining owner-only create and background consumers and completion of the dynamic, indirect and denied-HTML path matrix. Target-only evidence includes real Sepidar and PBX transport and restored-tenant grant and browser behavior. The branch is ready for focused sandbox checks of the verified paths; catalog-wide simulation readiness is still open.

### Simulation gate

1. Use restored User and CRM databases and a Sepidar sandbox. Use a user with an unrelated role but a valid grant, a legacy-role user with a personal deny, and an external customer with Own plus a linked and an unlinked record. Check direct endpoints, filters, exports, and initial and dynamic HTML before and after live revocation.
2. In two browser sessions, grant access to one shared task and deny access to its sibling. Create and revoke access to the previously visible task. Verify that SignalR payloads carry no identifiers, the stale card disappears, and direct card requests for the denied ID return no data.
3. Configure a voucher create condition on initial status and a linked Warehouse prerequisite. Use an owned and a restricted destination. Submit a permitted payload, a mixed-product payload, and a forged Warehouse ID and status. Confirm failed requests create no row. Exercise simultaneous approval/delivery and inspect one stock movement per voucher.
4. Publish one Release Note per audience. Check roleless users, selected and unselected users, an explicitly denied reader, and admin preview without public read. Verify history, popup, acknowledgement, and direct endpoint responses. After a denied recipient's grant is revoked, verify no protected payload is queued for delivery.
5. Test Sepidar direct external number search separately from CRM-derived customer and quote filters. Exercise link creation/deletion, timeout recovery and retries against disposable accounting records. Compare CRM and Sepidar outcomes independently after a partial failure.

## Focused development closure

- Warehouse manual receipts, new warehouse products and voucher-generated stock movements use the shared proposed-record evaluator. Each movement checks its actual product and, where present, its voucher. A product staged for a receipt remains inside the stock transaction. Denial rolls it back. Voucher delivery changes status only after all proposed movements pass.
- The new warehouse-product button is created after the warehouse response authorizes it. The warehouse page no longer sends the button in its initial HTML.
- Carizo creation and group assignment use the same proposed record and exact grant, including the canonical actor and any linked deal or report.
- The payment approval operation evaluates the eight deposit/return keys using their exact conditions and dependencies. Its payment table batches the approval decisions. Customer creation, Customer.AssignSelf and Deal creation also use the exact conditions and record context at the write boundary.
- Wallet application omits controls for denied wallet rows or an unverified destination. The existing browser action now posts an antiforgery token. The command rechecks UseWallet, destination visibility and current authority before saving.
- The [50-key trace](ACCLEVEL-ACCESS-INVENTORY.md#disposition-of-the-50-trace-candidates) records 25 keys with implemented operations and 25 without a matching product operation. No keys were removed and no missing CRUD features were added.
- All three targeted LocalDB tests passed. A disposable authenticated MVC fixture passed 13 Warehouse checks, including successful receipt, rejected movement type, rollback of a newly staged product, unchanged voucher on denied delivery, and one outgoing stock movement under concurrent requests. A separate local policy fixture passed five checks for configured customer category, deal financial status, and exact linked-customer visibility.
- The wallet fixture passed eight authenticated MVC and Razor checks on disposable data. It verified both button dispositions, the antiforgery token, rejection of GET and tokenless POST, explicit record denial and the authorized write.
- The final Razor solution build passed with zero errors. The complete solution test run with both LocalDB fixtures enabled passed 172 tests with zero failures and zero skips. Onion project references, coding-standards structure, touched JavaScript syntax and diff whitespace checks passed.
- Keep operational acceptance and the target simulations above separate from this development pass. Do not treat the presence of a policy binding as evidence that an unimplemented product operation exists.

## Test cleanup and publish isolation

- Removed `Deployment/SelectedUsers-Scope-Tests.md`. Its manual rollout instructions assumed Customer was the only selectable-owner module and that a rollout flag reinstated legacy roles. Current behavior and verification are recorded in the catalog skill, this checkpoint and the access tests.
- Recycled seven disposable AccLevel fixture directories and 23 standalone run logs and path markers. Retained the automated domain, LocalDB, endpoint and browser cases. Shared assertions at different boundaries serve as regression checks. The Access Catalog console runner remains the lightweight CI entry point.
- Marked all three test projects non-publishable. The default Debug publish manifest contained 389 entries and no test artifacts. The Release FolderProfile manifest also contained no test artifacts when computed without compression. The default Release manifest check reported two missing compressed assets referenced by the existing cache. No publish destination was written. Microsoft Playwright remains an application dependency for production document rendering.


## Attachment follow-up (entity 49)

- Added the allowlisted Attachment parent mapping, registered SQL record policy and typed attachment-parent/attachment-type condition descriptors in the existing rule catalog. Persisted checks intersect the attachment's creator scope and action grant with exact parent visibility; proposed-record checks cover existing parents. Deposit links and chat membership remain required. Added domain mapping regression tests.
- Not activated: existing attachment callers still use their previous grants. Migrate shared lists, file middleware, standalone and embedded writes, parent-and-child creation, and permission-aware UI; verify every attachment type, legacy grant mapping, SQL translation, direct HTTP and browser behavior before the final preview-first registration handoff. No SQL registration, production configuration or database changes. Build and tests were not run in this environment.

- Follow-up: routed the shared attachment list, pre-factor receipt list and direct private file authorization through Attachment.View. Standalone pre-factor attachment editor now evaluates independent Create and Delete grants on the server, validates exact parent and type, stamps protected fields, and emits upload/delete controls independently. Manual customer approval now checks the attachment requirement on the server. The card entry gate is a general View capability; exact record conditions are evaluated by the editor endpoint. Batched record-level entry rendering, remaining embedded attachment writes/read projections, catalog registration/grants, and SQL/HTTP/browser acceptance are still open. The branch must not be published before the remaining migration and grant registration. No build or runtime tests were run.

- Migrated attachment read projections for Cash, Transfer, Accountancy, SupplyFactor, Payment, Contract and Chat to Attachment.View. Chat redacts denied file URL/name metadata from detached response entities. Other embedded writes, workflow-driven reparenting/deletion, registration and runtime acceptance are still open.

- Added shared `PrepareAttachmentChangesAsync` on IDocumentAccess: server-stamped upload proposals, exact parent/type and record Delete checks, file type/size validation, canonical persisted deletions, and fresh write-authority checks. Routed SupplyFactor, Payment (supply flow), Cash and Transfer CQRS attachment writes through it, saving a newly created parent inside its existing transaction before checking the attachment; physical deletion is deferred (soft deletion). RequestAmount payment workflow, Contract, Chat, Factor payment/reparenting and workflow side effects, dependent UI and registration remain open. No build/runtime test results.

- Static follow-up: added the explicit Transfer rollback contract/implementation for denied writes, constrained Chat parent visibility to nondeleted messages/conversations, and made Chat rendering use a separate authorized file-URL map rather than modifying tracked response entities. Build/runtime validation remains required.

- Migrated the request-payment workflow, contract writes, Chat upload/message deletion, pre-factor payment receipt upload and both Accountancy payment/return attachment paths to exact Attachment checks. New document parents are saved within existing transactions before evaluating attachment creation. A pending pre-factor receipt move requires source Delete and destination Create for the preserved owner and exact destination; unchanged submitted records are never written. Chat upload control uses the general capability and exact authorization remains in the command. Remaining: workflow-driven cleanup, complete UI controls/record-level gates, consolidated registration/grant mapping and runtime validation. No tests or operational SQL executed.

- Corrected receipt-reparent tracking so only authorized moved records are attached for mutation. Pre-factor sales rejection and backward transitions now check exact Attachment.Delete for every affected live pre-factor attachment before changing state, and soft-delete rather than removing physical files. This is intentionally a stricter prerequisite when the workflow would delete attachments; no permission is inferred from ChangeStatus or ApproveSales.

- Registered Attachment in the shared owner Scope allowlist (Own/All/selected/excluded) and added console and SQL integration regression cases for stage-2 creation without PreFactor.Edit, exact parent/type, creator scope, explicit denial, private file delivery and tampered upload/delete requests. Prepared `Deployment/RegisterAttachmentAccessCatalog.sql` (preview-first, no new grants), and updated the consolidated bootstrap to declare Attachment.View/Create/Delete. This is staging, not final SQL handoff: do not apply on production or publish. No blanket legacy grant copy was attempted because attachment ownership and parent-operation scopes are different; review target grants and assign explicitly before simulation. Runtime and remaining UI audit are open.

## Accountancy edit/delete workflow parity
- Compared the shared payment partial on main with AccLevel. Main used a single canEdit gate for both buttons: ordinary owner/manager access was limited to initial/rejected and open orders, with a special admin/financial creator exception. AccLevel Delete previously omitted the status restriction. Both actions now inherit initial/rejected through the shared configurable assignment rule catalog and intersect the same existing mandatory financial safeguards (no first, settled, deleted or financially closed records). Separate grants and scopes remain independent; an authorized Own assignment with no default condition can reproduce the status exception without a role fallback. The old role-specific closed-order exception is not restored; existing financial closure protection is retained. The shared partial uses batched policy decisions and does not render denied buttons. Added SQL regression coverage; runtime verification pending.

## PreFactor stage 6.3 checkpoint (2026-12-07)

Stage 6.2 CI succeeded. Stage 6.3 implementation and regression checks: [stage 6.3](PREFACTOR-CARD-STAGE-6.3.md), [93 decisions](PREFACTOR-CARD-DECISIONS.md). Read the current HEAD CI result before stage 7. The existing scoped filtered list response drives in-place reconciliation; legacy lists remain compatibility paths. Browser/SQL acceptance and measured server-side performance are outstanding. User will configure grants manually; no grant deployment, migration execution, main merge, or stage 7 without explicit instruction.

## PreFactor stage 7 checkpoint (2026-12-07)

Stage 7 implementation and successive user UI corrections are recorded in [stage 7](PREFACTOR-CARD-STAGE-7.md). The latest handoff above supersedes this historical checkpoint. Before broad migration, retain the runtime acceptance gates and verify current HEAD; no migration execution, grant change or main merge.
