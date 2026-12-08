# PreFactor card consolidation — stage 8: common-card readiness

Date: 2026-12-08. Source baseline: 7f75144e82cd7315f9f80bc0c88df94f3685969b. The user explicitly cancelled the intermediate migration of supply, finance and sales tabs to the shared card. The sole destination is Views/PreFactor/_PreFactorCards.cshtml, already used in general Cartable, customer profile and deal modal. Keep every legacy pre-factor partial until the user accepts readiness; do not change or remove role tabs or other module sections. The earlier 8.2–8.7 sequence is superseded.

## Source-level parity matrix

| Legacy card | Capability | Shared destination |
| --- | --- | --- |
| Supply | Serial, deal, registration/approval/validity, customer code/name/agent and experts | Shared facts/customer fields; approved date rule from stage 7; restored stored customer-code fallback |
| Supply | Supply total, missing and incomplete item coverage | Batch PreFactorCardReadRepository contextual Supply.View and PreFactorSupplySummary; unregistered/partial/complete button |
| Supply | Approve, reject, reject and return, independent sales price | Common workflow rules (1; 2–3 undo; 1–3 return), shared price modal and dedicated permissions |
| Supply | Production voucher numbers/list/create/print | Shared OrderHead.View contextual list; create inside modal with Create, stages 4–6, deal lock. Old direct creation at stage 7 intentionally not reproduced |
| Financial | Final amount, prepayment, state | Canonical PaymentAmount, paid and remaining, state; old separate approximate/visible-only totals intentionally superseded |
| Financial | Statement list and two role-specific pending counters | Common statement button and status/total count, contextual list; old finance/MD count labels intentionally replaced, not separate role cards |
| Financial | Approve and reject/return | PreFactor.ApproveFinancial and RejectFinancial independently; approval requires >=1 active statement and every statement approved, not merely visible rows |
| Sales admin | Approximate balance, financial rejection status, approve/reject, close | Real balance, current return marker, shared stage-4 actions and Close; sales deposit requirement. Historical rejection flags are not permanent card badges per latest user decision |
| Sales expert (disabled tab) | Rejected/pending-customer/sent-financial/expired list groups, send link, manual approval, preview, statements, close | Common SendToCustomer (2/3), ApproveCustomerManual (3), Preview (2–7 and terminal historical eligibility), contextual statements, Close/RestoreInvalid; old groups are list filters, not separate cards |
| All | Preview, customer link, attachments and descriptions | Common action/description partials, exact customer View, independent attachment capability, Razor-encoded note; previous HTML data not sampled |

The old list filters, order and counters (including sales financial-rejection sort and nonzero-receive ordering) are documented in the stage 8.1 inventory. They are **list features** to consider in the module-oriented PreFactors tab, not prerequisites for migrating old role views. Preserve other tabs' Accountancy, RequestAmount, Transfer, Deal, SupplyFactor and unrelated module operations.

## Corrections in shared infrastructure

1. Cartable/Index lacked the shared MobileModal host even though the card renders SendToCustomer. Added once under PreFactor.View, SendToCustomer capability and internal account gate. Existing Deal and CustomerProfile hosts remain unchanged. The shared SMS modal clears old phone/record on open, disables submission until the current read succeeds, ignores stale responses and prevents repeated submissions during a request. No server grant or workflow changes.
2. The assignment form used the bare PreFactor ID and its select was found through a document-global ID. General and deal modal can contain the same record. Use existing stable operationsId plus assignment suffix and clicked form-local select. Preserve legacy regUtamin invocation compatibility. A future module tab that coexists with general must supply its own stable presentation host identity; PassType/host identity never authorizes an operation.
3. The shared batch reads authoritative Deal.FinancialStatus in the existing parent projection and carries it to preparation, rather than treating an unloaded navigation as open. Legacy no-details preparation remains compatible. No per-card query, no new grant and no change in underlying mutation policy.
4. Preserve fallback stored customer code from the already-visible pre-factor when no linked code is loaded. Added focused domain checks for resend assignment, sales-price stage coverage and deposit gate. No schema or migration.

## Verification and outstanding issues

Source comparison completed for the four named legacy views, existing shared views/actions, workflow rules, batch repository, primary controller paths, shared JS and modal hosts. This is not exhaustive runtime certification. CI should build Razor and run JS/domain checks on this commit; check result separately. No local SQL or authenticated CRM/browser available to verify real record Scope/deny, SQL translation, closed-deal state, multiple hosts, SMS, supply modal or performance. Stage 8 remains pending user/runtime acceptance, not a basis to delete files yet.

Additional acceptance concern: Complete calls GetUndeliveredOrderHeads requiring OrderHead.View; a null response currently falls through to completion confirmation, while ChangeStatePf also marks related order heads delivered. The existing independent Complete permission and its related order mutations require explicit business/policy verification; do not silently make completion depend on OrderHead.View or change mutation semantics as part of this card parity review. Test both successful preflight and denied/failed preflight, exact related-order rules and financial locks before deletion. Existing known limitations of historical HTML and connector failure behavior still apply. New list host identity, filters and list refresh integration belong to the module tab step, not old-tab transfer.

No old partial, role tab, independent module, grant or migration changed. Do not start stage 9 or merge main. Before deletion: verify all card features in general, customer profile and deal hosts; compare SQL/HTTP/HTML timings in the same fixture; user approves readiness. Then build the module tab and remove only obsolete role-specific pre-factor sections and proven-unused dependencies, keeping all other module sections until their approved replacement.

## Independent stage 8 re-review

The prior code commit cb194c28d9fb03906123010ceefdf71441e73c3f passed CI run 47998088327. A second source review confirmed two additional gaps and corrected them:

- Statement display count/state now uses the authorized contextual Accountancy list (one additional grouped query per nonempty 500-ID page only with Accountancy.View); actual PaymentAmount, paid total, deposit count and all-active-statement approval invariant remain independent of visibility. Zero visible statements still allow the related modal for a linked customer under the existing rule. No per-card query. Financial deal state uses IgnoreQueryFilters on closed deals like OrderFinancialLock rather than filtered navigation.
- Completion preflight distinguishes failed/stale/empty HTTP response from a valid empty list. It clears old content and captures the record/revision, prevents double confirmation, and does not request unauthorized order details. Complete remains independent for the parent; where the same command also marks undelivered nondeleted vouchers delivered, it checks the existing OrderHead.ChangeStatus policy (including mandatory financial lock) for every affected row before mutation. No partial child update or change to grant configuration. This enforces the already documented independent child-mutation policy. If no child mutation is required, Complete alone remains sufficient. SQL and actual browser tests with permitted/denied/closed children remain required.

No old card, old tab or other module removed. No migration, main merge or stage 9. New CI and actual runtime acceptance still need confirmation. Stage 9 can be planned after acceptance; do not treat static checks as exhaustive bug-free certification.
