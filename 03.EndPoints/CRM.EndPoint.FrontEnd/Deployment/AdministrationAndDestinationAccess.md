# Administration and destination permission split

## Implementation

All gates use effective catalog permissions through the existing document-access service. There is no role-name fallback. No entity is added and no unused permission is removed.

| Permission | Operations |
| --- | --- |
| ASetting.ViewUsers | User directory, details and user-management navigation |
| ASetting.CreateUser | Current and legacy user creation |
| ASetting.EditUser | Profile editing; changing roles requires ManageAccess separately |
| ASetting.DeleteUser | User deletion, with administration continuity protection |
| ASetting.ResetUserPassword | Independent password reset and password changes inside profile editing |
| ASetting.ViewAccess | Access-catalog page, permission holders, role/user grants and history reads |
| ASetting.ManageAccess | Existing key retained for catalog definitions and changes to role/user grants |
| ASetting.ManageRoles | Create, rename and delete roles; legacy routes share the same application service |
| ASetting.RestoreAccessHistory | Restore preview, restoration and manual restore-point creation |
| PreFactor/Factor/SupplyFactor.EditExternal | Destination edit forms and writes |
| PreFactor/Factor/SupplyFactor.SynchronizeExternal | Destination synchronization previews and writes |

ASetting.View remains the existing settings prerequisite. User-management operations require ViewUsers. A profile write cannot change a password or role memberships without their additional exact grants. Creating a user's initial password belongs to CreateUser. Password resets use Identity reset tokens and invalidate the security stamp.

Destination edits/synchronizations remain constrained by the source document's View and action Scope. Existing destination locks, fiscal-year checks, linked-document constraints, concurrency tokens and transaction logic remain intact. History reads are gated by source View; per-record capabilities independently control export, edit, synchronization and deletion. The send action is created from an authorized template only after the history response grants export for the current source. Deposit financial history now returns per-record export/edit/synchronize/delete capabilities alongside its existing fields.

Read-only access administrators receive summaries instead of grant editors. Unauthorized forms, actions and role selectors are omitted rather than CSS-hidden. Existing AccessLive snapshots and ASetting permission revisions drive live refresh; no new per-permission HTTP requests were added. The legacy user-role editing routes publish through the same shared notifier, targeting only the affected user. Admin and catalog page entry gates use their specific ViewUsers/ViewAccess action.

## Role review

The original 71 candidate lines and additional role-value patterns were reviewed. Actual authority paths corrected in this batch:

- ExternalTransferOptionsService: replaced fixed financial role lists with ExportExternal and source record Scope.
- FactorController.regAccountancy: initial workflow routing uses the exact effective approval capability for the accountancy type/payment method.
- FactorController.GetFactorCount: removed unused role-dependent queries; its existing authorized response is preserved.
- PaymentPermissions: removed obsolete role flags and the hard-coded username exception. Pre-factor approval and batch submission controls use central document access; unauthorized controls are absent from returned HTML. Batch submission requires access to every affected accountancy, including hidden rows.
- ReleaseNoteAccess: customer/employee audience classification uses account fields instead of role names.
- Self/last-manager protection and history restoration: replaced the fixed senior-admin role with effective active management grants, respecting direct denies. Persisted continuity checks run inside existing Identity transactions. Role deletion cannot bypass the permission-disposition workflow through its legacy route.
- Removed unused role-check convenience methods from ClaimsPrincipalExtensions and ApplicationActor.

The expanded scanner reports 49 remaining candidate lines. These are not 49 uncorrected authorization gates. They belong to these reviewed groups:

| Group | Remaining uses |
| --- | --- |
| Role administration | AccessCatalogAdministration, AccessCatalogRepository and assignment inspector, AdminUserRepository, Admin role forms/actions; read and modify actual memberships or grant sources |
| Assignment candidates | Account user selectors, pre-factor expert assignment queries/commands, Chat sales-expert selector and TaskServices financial work distribution; role membership selects a business assignee, not the acting user's authority |
| Audience selection | Release-note SelectedRoles audiences and PushService delivery lists; not module-operation grants |
| Presentation metadata | CurrentActor roles, current-account role labels, GetRoleNames, layout/client role metadata; no authorization decision |
| Repository contracts | GetRoles/GetInRole interface definitions and implementations |

The scanner now also detects roles.Contains/Any and IsInRole method-group checks. Deleted tracked files are skipped until commit. Scanner counts are an inventory, not proof of complete runtime security.

## Manual SQL handoff

Run SplitAdministrationAndDestinationPermissions.sql on SimuUserDb only. First inspect its default preview, then set @Apply=1 and execute the whole file.

The script creates 14 permissions: eight administration grants and six scoped destination grants. New administration assignments copy existing ManageAccess assignments. New destination assignments copy the corresponding ExportExternal assignments. Direct allows, denies, scopes and selected/excluded members are preserved. Only newly created target permissions receive copies. Re-running never re-adds revoked assignments; existing targets and assignments are preserved.

Read-only verification found all four source permissions active. The three existing ExportExternal sources are unscoped; the new edit/synchronization permissions intentionally support Scope. No source grant is broadened during copying. ManageAccess is retained and receives a more precise title/description. Run this handoff after the general catalog setup on a new database as well.

SQL application and effective new grants are pending the operator's execution. No script, migration or database write was executed by the agent. Restart the local application and reload the page after applying the script; raw SQL does not publish an AccessLive event.

## Verification

- Release frontend build: passed, zero errors; existing project warnings remain.
- Changed JavaScript syntax: checked with node --check.
- Registered password-reset handler smoke: passed with ResetUserPassword and without EditUser; denying ResetUserPassword prevented repository calls. The repository was a test double; no database writes.
- Lightweight read-only catalog initialization check: passed with mutation forms/actions absent.
- Source permission metadata: verified through read-only EF queries; no personal data or connection strings printed.
- Onion project-reference check: passed; source boundaries were reviewed separately.
- Browser interaction, database script execution, comprehensive simulation and exhaustive runtime tests: not performed.

## Deferred by user

Permission dependency changes (including Deal.ViewOverdue), any-stage pre-factor edit/delete, unused catalog CRUD permissions, Customer.RebuildDerivedData and the independent Taxation module are unchanged.

## Accountancy destination follow-up

Run SplitAccountancyDestinationPermissions.sql separately on SimuUserDb. This adds Accountancy.EditExternal, Accountancy.SynchronizeExternal and Accountancy.DeleteExternal with record Scope. Only newly created permissions inherit ExportExternal assignments, preserving direct denies, scopes and selected/excluded members. Existing target assignments are never overwritten or restored on repeat execution. This follow-up does not depend on executing the administration/destination split first.

History reads require Accountancy.View. The financial-history launcher requires at least one of the four destination actions, including source record Scope. Receipt/note and spent-cheque payment editing require EditExternal. Synchronization previews and submissions require SynchronizeExternal. Actual destination deletion, related cheque-operation deletion and cleanup of a confirmed-missing mapping require DeleteExternal. Creating receipt/note documents and new cheque operations continues to require ExportExternal. The shared SourceAsync loader applies the requested action through IDocumentAccess before loading the source, also protecting service calls outside MVC. Maintenance/synchronization resolves its own action rather than falling back to export or edit.

Business eligibility, supported payment methods, cheque state, destination dependencies, concurrency tokens, fiscal-year checks, financial calculations and cross-database recovery are preserved. Capabilities are calculated once for the current source, outside the per-destination history loop. Unauthorized send, edit, synchronize, delete, pending-retry and cheque-operation actions are not constructed in JavaScript. The send action reuses ExternalFinancialHistory.setSendPermission for Accountancy as well as sales/supply documents.

SQL application and browser/runtime integration on the new grants remain pending; no database or Sepidar writes were performed by the agent.

Accountancy follow-up verification: Release frontend build passed with zero errors; depositFinancial.js syntax and the Onion project-reference check passed. A lightweight service-boundary check confirmed that ExportExternal cannot authorize edit/delete and EditExternal cannot authorize synchronization; denials occurred before repository or Sepidar calls. No browser simulation or database writes were performed.
