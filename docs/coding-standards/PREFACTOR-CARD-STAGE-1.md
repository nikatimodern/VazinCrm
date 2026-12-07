# PreFactor card consolidation — implementation stage 1

Baseline: dfbfe00ab6b21188cdd927dbd6259eeac96ba09e. Scope: request-local card preparation and legacy view compatibility only. No new business rule, grant, payment formula, modal, layout, database schema, or API response contract is introduced here.

## Implemented foundation

- `PreFactorCardViewModel` is a scalar presentation snapshot, separate from the persisted entity. Source amount fields are explicitly named as legacy inputs, not a canonical final amount or balance.
- `PreFactorCardDataService.PrepareAsync` builds one batch per rendered list from already-materialized rows, checks View and per-action permissions through the existing registry, and resolves visible customer IDs as a set. No direct DbContext, external integration, new persistence contract or mutation.
- The four active legacy card views consume this batch. The old row remains available for existing partials and JS arguments until their planned migration. The old finance/sales/supply projections remain authoritative for their existing legacy views; do not treat unpopulated entity fields as real totals.
- General-card restrictions on deal closure are preserved exactly for the existing action group; specialized cards retain their previous action groups. Page-specific behavior will be removed only in the approved workflow/JS phases. The batch is presentation-only; write endpoints must still authorize each operation.
- Supply View and OrderHead Create capability checks are moved outside its card loop. No per-card policy calls remain in the four outer card views. Existing child partials are not migrated yet.

## Consumer inventory

| Entry point | Existing source | Current view |
|---|---|---|
| Combined cartable | CartablePresentation.PreFactorsAsync / CartableEffects | PreFactorAcceptedPartial -> _PreFactorCards |
| Customer profile / deal | CustomerAdapters.RenderPreFactorsAsync (GetAllPreFactorPartial with PassType) | _PreFactorCards |
| Supply cartable | CartablePresentation.SupplyAsync / GetCartableSupply | GetPreFactorTaminExpert |
| Finance cartable | CartablePresentation.FinancialAsync / GetCartableFinancial | GetPreFactorFinancialExpert |
| Sales approval cartable | CartablePresentation.SalesAsync / GetCartableSales | GetPreFactorSalesAdmin |
| Disabled legacy sales workspace | GetSelesExpertPartial | Not enabled or edited |
| Factor/GetAllPreFactorList | Selection/list UI, not the shared card | Out of scope |

Shared dependencies: _PreFactorActions, _PreFactorProgressTracker, _PreFactorSideLabels, _PreFactorDescription, _PreFactorFactorsCountPartial, Cartable/Index modal hosts, preFactor.js, cartable.js, cartable-supply.js, accountancy.js. Earlier inventory: PREFACTOR-CARD-INVENTORY.md. Recheck all call sites before removing legacy contracts in stage 10.

## Amount semantics to reconcile in stage 3

- PreFactor entity comments identify PaymentAmount as remaining, SumTotalAmountTax as total after discount and tax; user-approved target is PaymentAmount as final amount with a separate presentation balance.
- PreFactorService.FillDetailsAsync overwrites PaymentAmount with total minus ReciveAmount and SumTotalAmountTax with total. UpdateTaxAmountPreFactor sets PaymentAmount to total plus tax. FactorController also assigns PaymentAmount in a pre-factor projection.
- CartableRepository.GetSalesAsync projects PaymentAmount as balance; GetFinancialAsync and GetSupplyAsync expose the entity amount in their existing views. The old general card has different total expressions by context.
- Do not persist or reinterpret any of these values in stage 1. Audit database writes, readers, exports, integrations and affected calculations before stage 3. Preserve existing formulas and visibility guards until their approved stages.

## Static performance baseline

The following counts describe explicit access-policy invocations at the outer Razor view level, not SQL round trips. Registry caching, conditions, related rules and SQL-backed policy paths affect actual command counts.

| View | Before (N displayed rows) | Stage 1 |
|---|---|---|
| General | View batch + 12 action batches + customer batch; fixed capability checks | Same batch groups and capability checks |
| Financial | N ApproveFinancial checks + customer batch | View batch + ApproveFinancial batch + customer batch |
| Sales | 2N action checks + customer batch | View batch + 2 action batches + customer batch |
| Supply | 2N action checks + 2N capability checks + customer batch | View batch + 2 action batches + customer batch + 2 fixed capability checks |

View batch revalidation in the specialized views is intentionally fail-closed; their repository queries already apply View. The registry may perform a bounded SQL query when conditions require it. No extra business-data query is introduced. Existing child partials may still execute checks. No new per-card database lookup is added.

Runtime baseline not measured: this change is performed through GitHub, without a running CRM/SQL test environment. Before final acceptance, capture SQL command count (including policy and external queries), response duration, response size, and render time with identical grants, filters, and datasets (empty, 1, 25, 100 rows); repeat warm runs and compare medians/p95. Record actual measured results separately. Do not equate policy invocation counts to SQL commands.

## Verification and next gate

- Preserve original labels, layout, button conditions and JS arguments; no CSS or JS changes.
- Existing CI builds the solution with Razor compilation and runs access domain checks.
- Review scoped View and action results with self/all/excluded grants, including condition-backed SQL evaluation. Verify empty lists and unchanged financial totals in all four legacy views.
- Stage 2 changes permissions and linked-record access only after approval. Financial formula reconciliation and full view-model projections are stage 3; action policy, TaminStep, JS, layout and consumer replacement remain separate.
