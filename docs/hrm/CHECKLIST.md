# HRM — implementation checklist
Update only with evidence. Counts are task counts, not effort. Design is not implementation. Baseline: main at branch creation, 2026-11-28. See ARCHITECTURE.md and root AGENTS.md. AI Core checklist is on ai-core; HRM is first integration but is independent of AI availability.

## H01 — Preparation
- [x] Create hrm from main (GitHub branch creation confirmed).
- [x] Read root AGENTS and mandatory Clean Code baseline/Onion and backend skills.
- [x] Record initial architecture, logical entities and scoped documentation instructions.
- [x] Inspect AppUser, Identity/CRM contexts, admin employee/account queries, attachment entity and AccLevel catalog context difference (TECHNICAL-DESIGN.md).
- [ ] Trace approval workflows, protected attachment download and actual catalog enforcement; approved catalog integration required.
- [x] Inspect current employee-to-Sepidar mapping keys and AppUser position/person references; distinguish user and payroll mappings.
- [ ] Verify existing organization/personnel records, payroll schema and safe migration/reuse paths.
- [ ] Identify device brand/model, firmware, LAN access, API/SDK and anonymized sample log.
- [ ] Confirm business rules, calendar, time zone, payroll owner and current effective legal requirements.
- [x] Draft personnel, organization, device, raw attendance and work-rule relational schema and ingestion contract (TECHNICAL-DESIGN.md).
- [ ] Review design, relationships, retention, security, and obtain schema approval.
## H02 — Personnel and organization
- [x] Separate departments, positions, organization chart, and HR settings into senior-admin pages linked by the shared HR menu. Department and position catalogs show distinct employees in effective primary assignments.
- [x] Keep individual career and assignment editing in the employee workspace and require an explicit editor or modal trigger to open an employee modal.
- [x] Verify Release compilation, SQL Server translation of catalog counts without a database connection, controller role metadata, and simulated menu and modal behavior for the separated pages.
- [x] Reuse the current HR tables for directory cards showing the effective employment period, primary department and position, and authorized direct manager. Profiles with no effective employment period display an unknown status.
- [x] Document the existing ERP position mapping, required additive career history schema, and dashboard classification and settings design in TECHNICAL-DESIGN.md.
- [x] Generate `20261205134159_AddHrCareerEvents` for CRMContextDb after explicit authorization. Review confirmed a nullable end reason, a career event table and its index. Database application remains pending.
- [ ] Verify directory projection against SQL Server and review the cards at desktop and mobile widths.
- [x] Implement senior-admin forms and commands for department and position maintenance, dated employment and assignment changes, career history, and the organization chart. The existing Identity positions can be mapped explicitly.
- [x] Implement the six dashboard cards and the mutually exclusive contract gap filters. Counts and filtered membership use the same employee-level indicators. Store the warning interval in the existing CRM settings table.
- [x] Generate and review `20261205135929_AddHrContractWarningSetting`. Its Up operation adds only the warning-days setting with a database default of 30.
- [x] Verify domain date transitions, future manager cycles, dashboard partitions, and SQL Server query translation without opening a connection. Check JavaScript refresh and save/error modal behavior with a simulated page.
- [ ] Apply the career event and warning setting migrations on an authorized database, then verify end-to-end saves, concurrent writes, modal interactions, and dashboard data with representative employee records.
- [x] Add five initial Domain entities with per-record constructor/date/reference validation: EmployeeProfile, EmploymentRecord, Department, JobPosition, EmployeeAssignment (uncompiled).
- [x] Add five per-entity EF configurations, named CRMContextDb sets, and bounded employee directory/history/assignment read repository contract and SQL implementation; source only.
- [ ] Complete scoped application use cases and transactional write repository; apply only an approved and verified migration.
- [x] Author CRMContextDb migration 20261128090000_AddHumanResources, Designer, additive snapshot update, and review SQL after explicit user request. Read-back structural checks: six new HR tables, no existing-table mutation in Up, Designer matches Snapshot; SDK/runtime validation pending.
- [ ] Run build, EF pending-model-changes check and generate/compare official EF SQL against actual baseline; test on a staging copy before production application.
- [x] Exclude the new AI/HR CRM-only configuration namespaces from Sepidar assembly scanning; verify matching source on both branches.
- [ ] Verify actual CRM and Sepidar EF models and repository SQL translation with build/tests.
- [ ] Enforce employee profile/history uniqueness, optional Identity link existence/uniqueness and non-overlap transactionally; build workflow.
- [ ] Enforce department/manager ancestor cycle checks, position existence and primary assignment overlap transactionally; build workflow.
- [ ] Restricted personnel documents, audit and permission/scope registration.
- [ ] Compact RTL personnel/organization UI, search/report/export authorization and tests.
## H02-C — Priority release: employee list, contracts and expiry reminders
**User-approved priority:** complete H02 and H02-C before H03/H04 attendance work. Keep all later modules in the roadmap. No dependence on AI or attendance devices.
- [x] Add distinct EmploymentContract entity, draft/approval/cancellation/termination transitions and linked renewal draft that preserves the predecessor (source only).
- [x] Add deterministic date-state and reminder-threshold policy (company-local date supplied by caller; inclusive end date; untested).
- [x] Add CRM-only EF mapping, unique contract number, employee/predecessor relations, checks and named DbSet (source only).
- [x] Add scoped, paged contract history and date-range read repository (source only).
- [x] Add HR menu, administrator-only preview workspace, paged employee list and create/edit modal source with top-of-list add button and existing-account selection; no production data enabled.
- [x] Extend employee profile with optional identity/contact/education/emergency contact fields, Persian birth-date parsing, national-code validation and uniqueness, and an additive CRM-only migration (20261128113200_ExpandEmployeeProfile); source and migration artifacts only.
- [x] Add employee profile detail, bounded account candidate lookup (IsEmployee, explicit authorized account scope, excludes linked accounts), create/edit repository and CQRS handler source; rowversion and unique constraint conflict handling; no Identity writes.
- [ ] Complete Access Catalog-backed scope and import authorization, scalable account search, actual DB migration, build and employee workflow tests.
- [x] Implement contract-specific command and serializable SQL write repository for draft create/edit, approval, linked renewal, cancellation and termination, overlap/predecessor checks, audit and rowversion conflict handling (source only).
- [ ] Verify actual transactional behavior, concurrent approvals and renewals, permission enforcement with the real Access Catalog, and employee employment/organization write rules.
- [x] Add read-only employee contract history section with independent contract-view scope, Persian dates and status (up to 20 most recent); source only.
- [x] Add single compact contract operation modal, Persian date parsing, history paging and computed expiry state/days remaining in the employee dossier; initial 30-day warning, Tehran business date, no live permissions or browser validation.
- [ ] Build cross-employee expiry dashboard, filters, configurable warning policy, approved successor reconciliation and reminder delivery.
- [ ] Implement guarded signed-contract attachment upload/download, independent sensitive-field access and audit.
- [ ] Implement daily expiry scan, durable reminders/outbox and deduplication, catch-up after downtime, assignment and renewal/non-renewal follow-up; reauthorize recipients and resolve superseded reminders.
- [ ] Add configurable warning thresholds (proposed 30/15/7/3/1/0 days), notification and cartable integration; expired/open-ended and approved-successor cases.
- [x] Register employee CQRS and repositories through DI with temporary AdminHrEmployeeAccess, server-side access checks and antiforgery. User explicitly approved full HR access only for the senior administrator role pending AccLevel integration. Other users remain denied.
- [ ] Complete actual Access Catalog adapter, permission-driven navigation and direct/indirect enforcement, approved migration and SQL, build, tests, browser review and pilot.
## H03 — Attendance devices (after priority release)
- [ ] Device catalog, credentials reference, health and sync status.
- [ ] Vendor-neutral adapter and first verified device implementation.
- [ ] Device-to-employee mapping and unmapped event queue.
- [ ] Append-only raw punches, deduplication, cursor transaction and retry/replay.
- [ ] Sync logs, timezone/clock reconciliation, offline recovery and multi-device tests.
- [ ] No biometric templates or destructive device operations by default.
## H04 — Work rules and attendance
- [ ] Work calendar, holidays and shift definition/assignment (fixed, rotating, flexible, overnight).
- [ ] Effective-dated rule sets, grace, breaks, daily hours, delay, early exit and absence.
- [ ] Daily attendance, incomplete punch detection, audited corrections and recalculation.
- [ ] Daily/monthly views, filters, reports and deterministic regression tests.
## H05 — Requests and self-service
- [ ] Leave types, entitlement ledger, hourly/daily and balances.
- [ ] Mission, overtime and attendance correction requests.
- [ ] Manager/HR approvals, rejections, separation of duties and notifications.
- [ ] Personal portal, own documents/attendance/requests, scoped access and mobile UI.
- [ ] Monthly review, approved snapshot, close/lock, authorized reopen and audit.
## H06 — Contracts and payroll
- [ ] Contract amendments and compensation components after H02-C priority release; base contract/expiry work is tracked in H02-C.
- [ ] Confirm payroll system of record (ERP or Sepidar), calculation/export ownership.
- [ ] Effective-dated legal rules, verified payroll, insurance, tax, benefits and deductions if ERP owns calculation.
- [ ] Loans/advances, installments, payslips and controlled access.
- [ ] Sepidar mapping/export, reconciliation, idempotency and approved human execution.
- [ ] Offboarding and settlement with financial review.
## H07 — Extended HR
- [ ] Recruitment and onboarding with human decisions.
- [ ] Training, certificates and development plans.
- [ ] Human-led performance/KPI, job-context review and fair access.
- [ ] Equipment/assets assigned to employees and handover/return.
- [ ] HR dashboard, department/period reports, contract expiry and work capacity.
## H08 — AI integration (first module)
- [ ] Agree normalized contract with ai-core; HRM works offline/without AI.
- [ ] Read-only attendance summaries, anomaly explanations, policy Q&A, source links.
- [ ] Overtime trends, aggregate shift capacity and cost insights with human review.
- [ ] HR documents and employee assistant under data policy; sensitive data LocalOnly after VM readiness.
- [ ] HR agents, scheduled findings, notifications and permission checks.
- [ ] No AI calculation of pay/leave, automated hiring, firing, discipline or pay decisions.
## H09 — Verification and release
- [ ] Unit/integration tests, shift/holiday/overnight, missing/duplicate punch, concurrency, month lock.
- [ ] Scope/permission, export/file/report/notification isolation, privacy and audit tests.
- [ ] Device outage/replay, payroll/Sepidar reconciliation and AI unavailable tests.
- [ ] Architecture checker, actual build, UI/RTL/mobile review, documentation and pilot.
- [ ] Approved cross-branch integration and release; no main merge without approval.

Evidence: v0.10 replaces the locked adapter with temporary senior-administrator access on hrm, per explicit user instruction. Both authenticated principal role and current Identity role membership are checked before resolving all non-deleted employee IDs and IsEmployee account IDs. All existing contract and education-document scopes are granted to that role only; no client-supplied scopes, no new migration or live DB writes. UI no longer shows the locked preview for unauthorized users. Build and runtime permission/browser tests remain pending. Replace this adapter when AccLevel is integrated. v0.9 contract command, transactional repository, DI and employee dossier modal/list added. Contract read/create/edit/approve/terminate scopes are independent; locked adapter still denies all real HR access. The provisional 30-day warning and Asia/Tehran calendar are assumptions pending company settings. No schema changes in this stage; no new migration required. No build, runtime tests, DB changes, actual notification delivery or main/ai-core changes. v0.8 moves create/edit into responsive Bootstrap modals and adds eleven nullable HR-only fields. Existing personnel/Identity records are preserved; initial migration is unchanged. A separate hand-authored additive migration, Designer, snapshot and review SQL have been committed; no SQL executed. Employment start date, status, department/position and contract/pay data remain separate from personal profile. Actual HR permission adapter, build, browser and migration verification still pending. v0.7 migration artifacts committed on hrm only. Hand-authored because .NET SDK is absent; not scaffolded by EF tooling. RowVersion explicitly required on all six HR entities. Up only creates six HR tables, indexes and constraints; Down drops those tables and their HR data. Review SQL assumes dbo and requires the preceding CRM migration record; not executed. No production migration, DB changes, data backfill, or AccLevel activation. v0.6 employee workspace and create/edit source added; actual HR access intentionally denied by default pending AccLevel integration and schema. Admin role permits preview shell only. Personnel code and account link are immutable in the edit form; existing account names initialized from verified IsEmployee account, later name edits affect HR profile only. Candidate lookup reads separate Identity context without cross-context atomicity; final uniqueness in CRM DB. Contract history read-only, not full contract CRUD. No live DB queries or writes, migrations, build or browser test executed. v0.5 adds contract source foundation and the user-approved priority release H02-C. Contract type is fixed/open-ended for now; expiry policy is deterministic and does not change employment state. No automatic notifications, writes, migrations or endpoints. Contract overlap, renewal authorization, approved-successor reconciliation, policy settings, company timezone and payroll fields remain open. v0.3 five HumanResources Domain entities added and read back from hrm. Per-record guards only; uniqueness, cross-record dates, cycles and permission require persistence/application checks. EmploymentRecord is the source of employment history; no duplicate employment state on EmployeeProfile yet. v0.4 adds per-entity mappings, named DbSets and read-only repository with explicit server-authorized employee ID set (empty set denies); code-level Sepidar configuration exclusion is in place, runtime model isolation remains untested. No DI registration, write repository, migration, device connection, UI, endpoint, database or main changes. Cross-record overlap, cycles and Identity validation remain pending. No checked-out repository or dotnet SDK; build and tests not run.

### HR organization UI and automatic catalog codes
- Departments and positions share the compact catalog layout; chart and warning settings have scoped presentation updates and distinct menu icons. Existing permissions, routes, assignments and warning policy are unchanged.
- New department and position codes are allocated independently, starting at 1001 or above the highest numeric existing code, including inactive and soft-deleted items. Allocation uses SQL Server UPDLOCK/HOLDLOCK within the existing serializable save transaction and retains the existing unique indexes. The create form and command no longer accept a user-provided code; existing codes are immutable.
- Source changes are committed on hrm. No schema or data migration is required. Existing records are preserved. Release build, live SQL Server concurrency verification and desktop/mobile browser review remain pending; no local .NET SDK or checked-out repository is available in this environment.

- [x] Consolidate the six personnel statistics cards into three grouped cards; add unknown employment and assigned organization filters while preserving existing filters and pagination. Source implementation only; Release build, SQL runtime and browser checks remain pending.

- [x] Source implementation: tabbed personnel dossier with separately saved employment and organization forms, scoped current/latest career state, reusable employment type choices, and existing career history command. No migration. Release build, database and browser verification remain pending.

- [x] Add linked ERP account dossier tab and scoped account activation/deactivation; preserve independent HR employment status and enforce account lockout in password and OTP login. Source checks only; build, SQL and browser verification pending.

- [x] Source implementation: optional birth certificate number duplicate validation for create/edit, normalized digit comparison, transactional check, and scoped field-specific conflict message. No migration or data changes. Build, SQL translation and concurrent integration verification pending.

- [x] Defer ERP position mapping to a dedicated future workflow. Remove the mapping field and column from job-position maintenance; reject mapping input in the catalog command and preserve existing LegacyPositionId values. Reuse the HR status switch for position create/edit; department hierarchy and controls remain unchanged. No migration. Source and JavaScript syntax checks only; build and browser verification pending.
- [ ] Design and implement independent position mapping, including the proposed many-to-one relationship and review of existing uniqueness constraints, after explicit approval.

- [x] Move account creation and existing-account association from personnel creation into the account dossier tab. Add scoped search for unlinked employee accounts, create via the existing Identity repository without roles and initially disabled, link/unlink with the existing unique AppUserId index, profile row lock and rowversion, and no account deletion on unlink. Superseded by the subsequent separate-create workflow below. No schema change. Build, browser and SQL integration verification pending.
- [ ] Verify cross-database commit failure and recovery, account link audit history, and separate AccLevel account creation/link/unlink permissions; review account editing and password-reset workflow separately.

- [x] Simplify account dossier into linked, unlinked, selection and creation states inside the same tab. Creating an Identity account no longer writes AppUserId; the returned account is selected automatically and an explicit Link operation is required. Cancel preserves the previous selection; unlink/link refresh only the account pane and dependent avatar, preserving other tabs and using the committed rowversion for the previously loaded matching personal form. Existing server permissions and one-to-one uniqueness remain enforced. No migration. Source and JavaScript syntax verification only; browser, build and database integration tests pending.


Contract dossier performance: HR contract clicks now show a local modal shell immediately and request the scoped ContractDossier partial via the existing CQRS dispatcher in contract-only mode; the directory indicators, search, employment and organization reads are skipped. Pagination uses the same cancellable partial request; full-page fallback and existing post-save snapshot refresh remain supported. Existing read/write scopes and warning-days settings are preserved. JavaScript syntax checked with new Function; .NET build, browser interaction and actual SQL timings not run. No migrations or live DB writes.
