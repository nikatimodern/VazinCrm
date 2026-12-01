# OrderHead, Supply, SupplyFactor, Accountancy rollout
Branch: AccLevel. UserConnection / UserContextDb only for catalog scripts.

## Current Accountancy approval permissions

Run `SplitAccountancyApprovalPermissions.sql` manually in SimuUserDb to upgrade existing
installations or after applying historical migrations. Current registration scripts create
the eight replacement keys directly. Its default `@Apply=1` applies
the change; `@Apply=0` previews it. No schema migration is required.

The entity title becomes `صورتحساب`. `Accountancy.Approve` is retired and never authorizes
runtime operations. Its existing role scopes, user overrides (including denies), and
selected/excluded owner lists are copied to all eight replacements. Existing replacement
assignments are preserved. Rerunning the script after retirement does not restore revoked grants.
After copying active grants, the source permission and its assignments are deleted.
Rerun the updated script to delete the inactive source left by its previous version;
existing replacement assignments and revocations are preserved.

| Kind | Payment method | Exact permission |
| --- | --- | --- |
| Deposit | Cash | Accountancy.ApproveDepositCash |
| Deposit | Cheque | Accountancy.ApproveDepositCheque |
| Deposit | Credit | Accountancy.ApproveDepositCredit |
| Deposit | Barter | Accountancy.ApproveDepositBarter |
| Return | Cash | Accountancy.ApproveReturnCash |
| Return | Cheque | Accountancy.ApproveReturnCheque |
| Return | Credit | Accountancy.ApproveReturnCredit |
| Return | Barter | Accountancy.ApproveReturnBarter |

Each permission controls approval, rejection and undoing approval for its exact combination.
Every operation also requires `Accountancy.View` on the record. Scope ownership remains
the accountancy creator. Debt and retired payment methods 5/6 have no approval grant.
The independent customer wallet (`Wallet`) and current transfer (`AccountancyTransfer`) remain intact.

Cash/cheque permissions expose the financial approval queue; credit/barter permissions expose
the supply queue. Queue records and counters use the same per-record predicate as Razor and
the mutation handler. No role name grants approval. Migration preserves the former broad
authority; administrators should then narrow finance/supply assignments as desired.

Manual SQL does not publish live notifications. Reload open pages after applying the script
and restart the local app to load the updated assemblies. Before the script runs, the new
code denies approval unless the new exact grants already exist.

## Historical initial rollout

Registration: `RegisterOrderSupplyAccountancyAccessCatalog.sql` (default @Apply=0) or migration `20261124234500_RegisterOrderSupplyAccountancyAccess`. They are idempotent inserts; do not overwrite role grants or explicit overrides. Keep separately for the eventual AccessCatalog_CompleteSetup.sql.

| Entity | Keys |
| --- | --- |
| OrderHead | View, Create, Edit, Delete, ChangeStatus |
| Supply | View, Create, Edit, Delete |
| SupplyFactor | View, Create, Edit, Delete, ManageAllocations, ExportExternal |
| Accountancy | View, Create, Edit, Delete, Approve, ChangeStatus, Settle, Transfer, UseWallet |

24 keys and 123 proposed role grants. Role memberships determine inheritance. Check local role names and grants in the preview before applying. No customer or supplier ERP-wide grants.

Scope: OrderHead uses creator or assigned supply expert. Supply uses creator or linked pre-factor supply expert. SupplyFactor and Accountancy use record creator. Selected/excluded user filters are supported for scoped keys, exclusions take priority. Creation and financial export are unscoped. The policy is request-local, shared by the main controllers, repositories and Razor actions.

Primary integration: OrderController, SupplyController (including financial export partial), AccountancyController, payment writes in FactorController, order/supply/accountancy read repositories, AccessLiveController and live editor locks. Independent banking, payment and warehouse modules remain under their existing policies.

## Staging checklist
- Apply the data migration or SQL after backing up UserConnection; verify the 4 entities and 24 permissions; check role inheritance/individual deny and all four supported scopes.
- Build the solution including Razor. Test all CRUD paths, batch order updates, item/attachment ownership, allocations, wallet, settlement, approval/rejection, and export with forged IDs and restricted roles. Test grants/revocations in two active browser tabs and open forms.
- Check all indirect readers and writers in Deal, Cartable, reporting, QC, warehouse, cash, request-amount and external mapping modules. Existing role checks in some application commands and cards remain additional restrictions; confirm the intended permission matrix before removing them.
- Check customer receipt/payment flows and permission boundaries. Test legacy financial totals with restricted views and related customer/deal references.
- Development config flags are present but default to false until these checks pass. Set individually to true in Development for controlled testing after the catalog exists. Do not activate in production before full review.

No database, build, browser or production verification was performed by the source-only change.

Development follow-up: all four enforcement flags are now true in Development only; runtime verification remains pending. Cash and transfer integration checks have progressed in the subsequent rollout.
