# Central access policies

`IDocumentAccess` is the public entry point for controllers, application services, repositories and Razor.
`DocumentAccessPolicy` is a compatibility adapter. Neither routes entity names with conditional authorization branches.
`AccessClientState` obtains presentation capabilities from `HasCapabilityAsync`; it does not maintain independent exceptions.
Dashboard widget/source rules live in `DashboardEntityPolicy`; the existing `DashboardAccess` helper is a forwarding adapter.

## Routing and ownership

`EntityPolicyRegistry` explicitly registers the 48 current catalog entities. Its dictionaries route entity keys and model types to their reviewed policies.
Unknown keys and model types deny access. Registering a catalog entry alone does not provide a new record-ownership rule.
Catalog-only policies support exact grants but deliberately deny record operations until a record policy is registered.
Role names are never consulted by these policies. `AccessScopeService` still resolves role grants and individual overrides, denies and selected/excluded owners.

The shared `EntityAccessPolicy<T>` controls View prerequisites, SQL filtering, record-ID checks and materialized-record checks.
Entity policies provide their ownership resolver and predicates. Creator-owned entities use `DocumentOwnerAccessRules`;
Customer and Deal use their dedicated resolvers. Accountancy approval resolves the eight exact grants inside its own policy.
The retired `Accountancy.Approve` permission is never used, although `Approve` remains the logical operation name.

Independent read operations such as `Deal.ViewOverdue` are declared in their entity policy.
They do not grant general `Deal.View`. Financial workflow restrictions remain in the corresponding Domain predicates.
Customer-bound external reads preserve their verified account-type/person boundaries.

## Queries and capabilities

- `HasAsync`: an unrestricted grant for the requested operation (all eight grants for composite Accountancy approval).
- `HasAnyAsync`: some valid ownership scope for the operation; no implied record authorization.
- `HasViewAsync`: the entity's read-entry rule, including its existing external-person boundary where applicable.
- `HasCapabilityAsync`: presentation readiness, including the policy's View prerequisite; it never replaces record authorization.
- `ApplyAsync`: apply the same policy before SQL materialization, counts, exports and projection.
- `CanAsync` / `AllowsRowAsync`: authorize an exact record through that policy.

Compiled predicates, resolved ownership and selected-owner validation are request-local.
Related-record and warehouse policies keep relational checks in SQL when the materialized row lacks the required relationships.
No global per-user permission cache or additional browser scope requests are introduced.

## Adding or changing a rule

1. Keep pure record/business predicates in Domain `AccessCatalog/Policies`.
2. Implement the entity-specific relational policy in Infrastructure `AccessCatalog/Policies` when necessary.
3. Register it explicitly in `EntityPolicyRegistry`. Do not add a branch to the public service or client-state builder.
4. Check presence, record/query scope and View prerequisites together. Preserve denies, exclusions and workflow state restrictions.
5. A creator-owned default policy is appropriate only after reviewing ownership; otherwise leave record access denied.

This refactor changes no schema, permission keys, role assignments or user overrides. No SQL execution or migration is required.

## Verification

Release build passed. Focused checks covered the real `admin` overdue-page gate, all 48 active catalog entities,
Customer/Deal/catalog presence checks, independent Own/All/None scopes, composite Accountancy approval isolation,
workflow restrictions, assigned ownership, unknown-entity denial and EF translation of warehouse and linked-record filters.
These are focused checks, not the deferred comprehensive access simulation or a full migration acceptance of every module.

## Document description defaults versus template administration

BaseDescription.View continues to protect PrefactorTerms administration and the legacy catalog read endpoints. Document editors call GetDocumentDescriptionDefaults with a required type (pre-factor or factor) and an optional existing document ID. IDocumentAccess.CanReadDescriptionDefaultsAsync authorizes new documents with the source Create capability; existing documents require Edit and record Scope through the registered entity policy. Unknown types/entities and empty IDs are denied. This grants no BaseDescription permissions and does not expose an unfiltered catalog.

The SMS acceptance page receives its terms in the already-authorized page response, instead of making a BaseDescription.View administration request. Existing SMS/public-link validation is unchanged. No catalog/DB migration is required for this fix.

Verification: Release frontend build passed with zero errors; changed JS syntax and direct Onion references passed. A lightweight check confirmed that document Create grants permit defaults without BaseDescription.View, catalog administration remains denied, and removing Create denies the defaults. Browser interaction was not exercised.

## Pre-factor lists in deals and customer profiles

Deal/GetAllPreFactorPartial accepts a deal ID and requires View on that deal. Customer/GetAllPreFactorPartial accepts a customer ID and requires View on that customer. Both dispatch GetRelatedPreFactorsQuery, require PreFactor.View, and apply the registered pre-factor View scope before loading data. The deal path does not require Customer.View or a customer relationship; CustomerId may be null. Parent source is selected by the server action, not an HTTP parameter.

Both paths retain the same count/html response and shared pre-factor cards, with their existing presentation context. No permission keys or database changes are needed. Release build and JS syntax checks passed; a small check with fake dependencies covered an unlinked deal, denied customer access, denied deal access, and the shared rendering contract. Real browser/database behavior was not exercised.
