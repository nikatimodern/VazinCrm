# PreFactor card consolidation — stage 5

Baseline 605b6ff4c77946e5b1e2f8ef28b5d8bcb2faae3a; stage 4 CI completed successfully.

## Findings and changes

The retired supply sub-stage consisted of TaminStepEnum, TaminStep and TaminStepTxt. Its active usages were:
- Workflow assignment, approval, rejection, restoration, and copying old values during edit (FactorController).
- Sales-price updates and AddSupply command: only set the secondary state; no business approval depended on it.
- A three-step tracker in the old supply card. The modal tracker in cartable-supply.js was already commented out.
- LogSystemService's exclusion list and EF model/snapshot.

Remove the domain properties/enum, assignments, obsolete audit exclusion, dead JS and tracker CSS. Remove only the tracker block from the old supply card because otherwise deleting the enum breaks Razor compilation; no other role-shaped partial is edited or redesigned. Main Pftype workflow, access policies, sales-price recalculation, supply operations, supply coverage summary and existing settings (SetAmountByRoleType, SetSupplyAmountByTamin, SetSupplyByTamin) remain unchanged. The AddSupply handler no longer reads settings or loads the parent merely to update the removed sub-stage; existing endpoint parent authorization and item relationships remain enforced. Empty input still fails.

## Schema compatibility

The existing CRMContextDb snapshot maps TaminStep to a required int and TaminStepTxt to a nullable nvarchar(max). Removing these from EF without a coordinated migration could fail new inserts. For now, keep both as shadow properties in PreFactorConfig only, without domain/JSON fields, business use, or updates to historical values. Existing records are not rewritten; new inserts use the normal int default 0. No new migration is generated or applied without explicit approval. When physical removal is approved, remove both temporary shadow mappings and generate a migration dropping the two columns, update the snapshot, and deploy schema and application together. Historical migrations must not be edited.

## Verification

Domain checks assert removal of both CLR properties and preservation of approval/undo stage rules. Build and domain tests run through CI. EF SQL insert/update verification, actual DB schema and browser checks remain outstanding. No database changes, no main merge.
