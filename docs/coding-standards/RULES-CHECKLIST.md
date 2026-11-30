# چک لیست قوانین

Status tracks written governance, not application-wide compliance. A checked section means its reference is documented. Operational enforcement, build and tooling activation are tracked separately.

- [x] 01 [Core principles](../../.agents/skills/erp-clean-code/references/01-core-principles.md) — Mandatory
- [x] 02 [SOLID](../../.agents/skills/erp-clean-code/references/02-solid.md) — Mandatory with justified exceptions
- [x] 03 [Naming](../../.agents/skills/erp-clean-code/references/03-naming.md) — Mandatory
- [x] 04 [Methods](../../.agents/skills/erp-clean-code/references/04-methods.md) — Mandatory; size targets recommended
- [x] 05 [Architecture](../../.agents/skills/erp-clean-code/references/05-architecture.md) — Mandatory
- [x] 06 [Code reuse](../../.agents/skills/erp-clean-code/references/06-code-reusability.md) — Mandatory
- [x] 07 [Exception handling](../../.agents/skills/erp-clean-code/references/07-exception-handling.md) — Mandatory
- [x] 08 [Database and EF Core](../../.agents/skills/erp-clean-code/references/08-database-ef-core.md) — Mandatory
- [x] 09 [Async and performance](../../.agents/skills/erp-clean-code/references/09-async-performance.md) — Mandatory; optimizations evidence-based
- [x] 10 [Frontend](../../.agents/skills/erp-clean-code/references/10-frontend.md) — Mandatory
- [x] 11 [Security and authorization](../../.agents/skills/erp-clean-code/references/11-security.md) — Critical
- [x] 12 [Comments and documentation](../../.agents/skills/erp-clean-code/references/12-comments.md) — Mandatory
- [x] 13 [Code cleanup](../../.agents/skills/erp-clean-code/references/13-code-cleanup.md) — Mandatory
- [x] 14 [Testing](../../.agents/skills/erp-clean-code/references/14-testing.md) — Mandatory
- [x] 15 [Git and change management](../../.agents/skills/erp-clean-code/references/15-git.md) — Mandatory
- [x] 16 [Quality metrics](../../.agents/skills/erp-clean-code/references/16-quality-metrics.md) — Recommended except zero new build errors and critical defects
- [x] 17 [Project instructions](../../.agents/skills/erp-clean-code/references/17-project-instructions.md) — Mandatory
- [x] 18 [Skill structure](../../.agents/skills/erp-clean-code/references/18-skill-structure.md) — Mandatory
- [x] 19 [Rule classification](../../.agents/skills/erp-clean-code/references/19-rule-classification.md) — Mandatory
- [x] 20 [Development workflow](../../.agents/skills/erp-clean-code/references/20-development-workflow.md) — Mandatory
- [x] 21 [ERP-specific standards](../../.agents/skills/erp-clean-code/references/21-erp-standards.md) — Mandatory
- [x] 22 [Automated quality control](../../.agents/skills/erp-clean-code/references/22-automated-quality-control.md) — Mandatory for applicable checks; rollout staged
- [x] 23 [Review checklist](../../.agents/skills/erp-clean-code/references/23-review-checklist.md) — Mandatory
- [x] 24 [Data integrity](../../.agents/skills/erp-clean-code/references/24-data-integrity.md) — Critical
- [x] 25 [Financial standards](../../.agents/skills/erp-clean-code/references/25-financial-standards.md) — Critical
- [x] 26 [API standards](../../.agents/skills/erp-clean-code/references/26-api-standards.md) — Mandatory
- [x] 27 [External integrations](../../.agents/skills/erp-clean-code/references/27-external-integrations.md) — Critical
- [x] 28 [Logging and audit](../../.agents/skills/erp-clean-code/references/28-logging-audit.md) — Mandatory; confidentiality Critical
- [x] 29 [Configuration and secrets](../../.agents/skills/erp-clean-code/references/29-configuration.md) — Critical
- [x] 30 [Concurrency and idempotency](../../.agents/skills/erp-clean-code/references/30-concurrency.md) — Critical for sensitive writes
- [x] 31 [Backward compatibility](../../.agents/skills/erp-clean-code/references/31-backward-compatibility.md) — Mandatory
- [x] 32 [UI/UX standards](../../.agents/skills/erp-clean-code/references/32-ui-ux-standards.md) — Mandatory
- [x] 33 [Dependency management](../../.agents/skills/erp-clean-code/references/33-dependency-management.md) — Mandatory

- [x] 34 [Onion Architecture](../../.agents/skills/erp-clean-code/references/34-onion-architecture.md) — Mandatory

## Rollout and verification
- [x] Existing root instructions and specialist skills inspected; preserve them.
- [x] Dedicated skill, 34 references and seven review checklists authored.
- [x] Root instruction integration, EditorConfig and structural validator authored.
- [x] Onion Architecture reference, checklist and project-reference checker authored.
- [ ] Execute project-reference checker in a checked-out repository and review source-level boundaries.
- [ ] Execute structural validator in a checked-out repository.
- [ ] Verify skill discovery with a real Codex session.
- [ ] Run solution build and applicable existing tests in configured SDK environment.
- [ ] Establish analyzer/format baseline and review new diagnostics.
- [ ] Configure and verify JS lint/format, dependency scanning and SonarQube as applicable.
- [ ] Activate and verify CI quality gate and branch protection with repository owner.
- [ ] Review branch and merge after explicit authorization.

No production code or database changes are authorized by this checklist.


### Access hardening handoff — 2026-11-30

- Implementation: account lock permission, internal-only customer maintenance, Factor scope in taxation, private financial attachments, destination deletion permissions, product export, Carizo assignment and CashGroup rejection safeguards implemented on AccLevel.
- Catalog SQL: `03.EndPoints/CRM.EndPoint.FrontEnd/Deployment/RegisterAccessHardeningPermissions.sql`; consolidated registration updated. Preview against SimuUserDb succeeded without writes: seven missing permissions, four grant-copy mappings. Existing grants, user overrides and exclusions remain authoritative.
- SQL application: user confirmed execution; read-only verification against SimuUserDb confirmed all seven new keys, the existing CashGroup.Delete key, expected role grants and zero pending grant/override copies. Effective permission scopes were checked from persisted role unions and individual overrides for 388 users. Granted counts: ChangeUserStatus 3, ViewUserEvents 3, Product.ExportExternal 3, Carizo.Assign 8 (Own), each DeleteExternal 11 (All), CashGroup.Delete 10 (All). These counts describe permission grants; endpoint access still requires View and record/business constraints. No database writes were performed by the agent.
- Verification: solution/Razor build, taxation fixture project compilation, JavaScript syntax checks and direct Onion project references passed. No unit tests, comprehensive simulation, external financial writes or browser authorization tests were run in this task, per the requested verification scope.
- Development activation: all relevant enforcement flags were already true and were verified after SQL confirmation; no flag change was necessary. The implementation uses effective permissions regardless of rollout flags. Production and main unchanged. Browser/endpoint runtime acceptance remains unverified and comprehensive simulation is deferred under the user's requested verification scope.
- Role audit: 86 candidate lines remain for semantic review; the inventory is not proof of completed authorization migration.


### GitHub main integration into AccLevel — 2026-11-30

- Merged GitHub main at e5011385 into AccLevel. Resolved nine conflicting files, preserving the current connection configuration, effective permission checks, record scope and Excel export scope while integrating the updated customer profile, shared cards and external invoice associations.
- Adapted imported invoice approval and customer-balance authorization to effective permissions. Automatic approval after external export additionally requires Factor.Approve before the external write. Customer totals are denied when any contributing record is outside the caller's readable scope.
- Verification: direct FrontEnd project build with Release configuration passed (zero errors, warnings remain); syntax checks passed for all seven changed JavaScript files; direct Onion project references and Git whitespace checks passed. Solution builds were blocked by DLLs held by the running Rider/debug process; the solution's Release mapping also targeted Debug output. The running application was not stopped.
- Read-only schema verification confirmed ASettings.EnforceExternalFactorApproval already exists. No SQL, migrations or financial writes were executed. Runtime/browser testing and comprehensive simulation were not run. main was not modified.


### Live access socket recovery — 2026-11-30

- User reported local AccessCatalogAdmin changes applying after manual refresh but not live. The save/publish handler and browser access-event listener remain present. The exact failing browser connection was not available for inspection.
- Fixed a confirmed client recovery gap: failed initial TaskHub starts and final disconnects now schedule one retry every five seconds. Successful recovery invalidates access state, including edits missed during disconnection. Intentional role reconnects share the same starter.
- Verification: JavaScript syntax and diff checks passed. A lightweight mocked connection check passed for initial failure, exhausted reconnect recovery, duplicate-close deduplication, intentional role reconnect and access-event forwarding. The running local server was confirmed to serve the updated script. End-to-end permission editing in the user's browser still requires confirmation; no database writes or backend changes were made.


### Cartable invoice column visibility — 2026-11-30

- The invoice column now requires Factor.View. The independent Factor.ViewExternal grant no longer keeps an empty internal-invoice column or its Cartable entry open after Factor.View is revoked.
- The page and its column partial reuse the central CartableAccessState. Cartable/FactorPartial also requires Factor.View, matching its JavaScript guard and the scoped invoice query. Existing server omission and single-column CSS are preserved; no visual redesign or client-side hiding was added.
- Verification: direct Onion project-reference and diff checks passed. The direct FrontEnd project/Razor build in Release passed with zero errors (warnings remain). Browser checks for live revocation and mobile/desktop layouts remain pending. No permission registration, SQL execution, migration, commit or push was performed in this fix.
