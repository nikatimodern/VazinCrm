# PreFactor card consolidation — implementation stage 2

Scope: access policy foundation, related record reads, split workflow action enforcement, and the shared card's existing actions. Legacy role-shaped card partials are intentionally untouched. The completed stage 1 CI was successful.

## Contextual read policy

`ApplyPreFactorRelatedViewAsync` supports only the allowlisted Accountancy (pre-factor deposits/returns) and Supply relationships. It uses the parent pre-factor View query and a viable child View grant, ignoring the child owner scope in this context only. Explicit deny, inactive/missing permissions, subject conditions, assignment record conditions, mandatory rules and dependencies remain enforced. The generic registry helper composes a SQL subquery, not one query per record. Deleted parents are excluded. The standalone child list query and every write policy are unchanged.

Consumers: Accountancy.GetPaymentsAsync(type 1), accountancy record preview fallback and totals authorization for types 1/11/12, Supply.GetSuppliesAsync. The parent record itself is checked in the accountancy list. The existing card amount and counter projections still use legacy calculations: reconcile those in stage 3. Other attachment, transfer, wallet, and parent-group details retain their independent policies.

## Workflow action split

| Previous | Replacement |
|---|---|
| ApproveTamin (rejection/undo) | RejectTamin |
| ApproveSales (rejection) | RejectSales |
| ApproveFinancial (rejection/undo) | RejectFinancial |
| EditSupply (sales-price updates) | EditSalesAmount |
| ChangeStatus | Complete, UndoComplete, Close, RestoreInvalid |

Existing approve endpoints retain their original keys. Rejection endpoints use only the replacement keys. RejectTamin and EditSalesAmount use the same assigned supply owner policy as their source actions. Edit/Delete retain existing draft stages. Complete/UndoComplete/RestoreInvalid restrict the valid source stage in the existing policy; ChangeStatePf no longer accepts arbitrary target codes. The shared card uses the exact keys for its existing complete/undo/restore buttons; the common JS guards and Close modal host are updated. The legacy role-shaped views have not been modified, and may still render actions with the old grants until the shared-card migration. Do not deploy the split independently of that migration.

## Permission registration

`Deployment/SplitPreFactorWorkflowPermissions.sql` is a preview-first, manual UserConnection script for the current condition-aware schema. It copies actual roles, explicit allows/denies, owner scope selections, assignment conditions and rule settings. It stops on ambiguous stored dependencies to ChangeStatus or pre-existing replacement keys. It retires ChangeStatus as inactive (historical row/grants retained; physical cleanup after all legacy consumers are retired). A rerun cannot recopy revoked grants. Historical CompleteSetup points to the split script rather than creating duplicate role-based grants. No DB writes or migrations were executed.

## Remaining integration and verification

- Stage 3: financial and supply aggregate projections/counter consistency; no formula changes in this stage.
- Stages 4, 6, 7: all shared workflow controls, modal access including read-only supply details, per-row operation capabilities, and context-independent refresh. Legacy card partials are intentionally not edited. Until shared UI is connected, split grants are not ready for deployment or activation.
- Stage 8/9: migrate role-shaped partials and workspace routing; remove obsolete ChangeStatus render references.
- CI domain checks cover owner scope parity and exact source-stage rules for Complete/UndoComplete/RestoreInvalid. Runtime tests with a real SQL test database must verify contextual read with no grant, self/all/selected/excluded scopes, explicit deny, conditions and dependency rules, unrelated parent, and mutation denial. SQL script preview/apply/repeat tests and browser validation remain required.
