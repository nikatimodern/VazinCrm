# PreFactor card consolidation — stage 6.1

Baseline: 133ad01cb7c6366dc3ec5de068a9a08e4eeb2dab. Stage 5 CI passed. User authorized only stage 6.1 and will configure user grants manually later. No automatic transfer or DB change is authorized.

## Inventory

| Producer / consumer | Current dependency | Stage 6.1 disposition |
|---|---|---|
| preFactor.js: runSharedPreFactorWorkflow | passType (0 cartable, 1 customer, 4 deal), refreshSharedPreFactorContext | publish record ID after server success |
| preFactor.js: shared Close modal | passType passed through modal | shared branch publishes ID; legacy modal callers retained |
| preFactor.js: AddPrefactor, delete, change assignees, manual approval, assignment/resend, customer SMS, complete/undo, restore, rejection | typeSubmitPfactor / type / passType, legacy lists and modal state | remaining producers; migrate in 6.2 after checking create/edit/delete response IDs and side effects |
| accountancy.js: ShowModalListInvoice, RefreshDataInvoice, refreshInvoiceSuccess, acceptFinancial | invoicePassType, route, tab and modal type | keep current behavior; migrate pre-factor-specific mutation invalidation and independent read/write controls in 6.2; preserve other accounting contexts |
| cartable-supply.js: sales price, supply, approval | cartable-only script/hosts and GetPreFactorTaminExpert | migrate shared hosts and success paths in 6.2; avoid duplicate refresh on save + approval |
| factor.js, order.js, preFactorExternalSoftware.js and attachment helpers | document modal / parent lists / passType | inspect and integrate affected pre-factor producers in 6.2; do not change unrelated consumers |
| cartable.js | active tabs, search and filter counters | one active-list adapter, uses existing authorized endpoints and their counters |
| customerProfile.js | customer list and deleted filter | page-scoped adapter; retains deleted filter |
| deal-documents.js | currentDealDocumentData and deleted toggle | scoped adapter, loaded deal ID recorded on list; protects against response from a different deal; updates matching nested-modal list |
| _PreFactorCards | passType in workflow/close calls | remove only pilot calls' context argument; add stable data-prefactor-id to authorized shared card |

PassType is still present in other legacy presentation and modal contracts, including ShowModalListInvoice and some role-shaped cards. Do not remove all references blindly: distinguish UI context from authorization and real operation kind. No permission decisions are added to JS; server authorization remains authoritative.

## Contract

`PreFactorChanges.publish(idOrIds)` only after successful mutation; GUIDs normalized/deduplicated; empty/invalid IDs ignored. Native notification `crm:prefactor-changed` has only immutable `detail.preFactorIds`. `PreFactorChanges.subscribe(key, refresh, {signal})` is the canonical refresh adapter. Unique keys avoid duplicate registrations; disposal uses PageRuntime scope abort. Refresh work is coalesced within a microtask and serialized per adapter, with one subsequent batch if more changes arrive during a request. Failed adapters do not turn completed writes into failed writes. No polling, SignalR subscription, package, client permission bypass, new database query or server endpoint.

Stage 6.1 intentionally uses the existing filtered list endpoints, not a new unfiltered card endpoint. This is a compatibility fallback, not final single-card refresh: a visible list is replaced by its existing authorized response, including counts and filtering out a record that no longer belongs. Inactive cartable tabs are not opened or fetched by an invalidation. The deal adapter can also refresh a matching loaded list temporarily hidden under a nested modal. Customer and deal preserve the deleted toggle. Existing search request concurrency is not redesigned in this substage. Card membership, new records entering filtered lists, all matching card instances, record-level refresh and counter-only updates need explicit server-authorized contracts in 6.2/6.3 or during shared card rendering in stage 7. Do not claim final item 91 is complete. Legacy producers still use legacy refresh, deliberately not both paths.

## Verification

- Added Node regression tests for invalid/duplicate IDs, coalescing, follow-up invalidations, duplicate registration, page abort and failure isolation; CI runs these and JS syntax checks alongside the existing solution build and access tests.
- No visual redesign, no changes to Controller, data services, permissions, migrations, role-shaped partials or amount formulas. Existing shared requests use sendApiRequest; adapters retain existing Scope, filter and response contracts.
- Browser checks (modal nesting, tab/filter switching during request, repeated navigation, customer/deal display and counts) and SQL/performance measurement remain outstanding. Stage 6.2 only on explicit instruction.
