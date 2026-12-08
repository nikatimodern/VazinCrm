---
name: crm-access-control
description: Implement, review, or measure Vazin CRM catalog authorization, record Scope, or permission-aware rendering. Use for changes to policies, grants, shared access checks, batch authorization, permission caching, or catalog-enforced access paths.
---

# Vazin CRM access control

Read the access catalog section of the repository AGENTS.md. Follow its registration, verification and handoff workflow for newly enforced entities.

## Find the policy and callers

- Start at the Domain contracts in `AccessCatalog/Repositories` and the SQL implementation in `AccessCatalog/Policies/EntityPolicyRegistry.cs`. Domain owns the permission and scope contracts. SQL owns query composition. MVC and Razor delegate through `DocumentAccessPolicy`. CQRS handlers depend on the Domain contracts.
- Map the exact action and record before editing. Trace direct endpoints, shared partials, data queries, exports, attachments, menus, background workers and SignalR where applicable. A page, PassType or dispatcher call does not authorize an operation.
- Keep role membership as input to the catalog grant calculation. Enforce effective grants, View dependencies, Scope, ownership, participants, related-record conditions and workflow state. Missing policy, grant or verifiable record denies. Explicit denies and exclusions must survive every path.

## Choose the right evaluation

- Use `HasAsync`, `HasViewAsync` or `HasCapabilityAsync` according to the policy contract for general capabilities. They do not prove access to a record.
- Use `ApplyAsync` before selecting rows, counts, totals, files or exports. Use `CanAsync` for direct record operations. Keep specialized policy constraints inside the same authoritative filter used for single and batch checks.
- For SQL-backed checks across a result page, call `AllowedIdsAsync(entity, action, ids, ct)` before rendering and use set membership in the loop. It applies the registered SQL policy in bounded chunks and projects only IDs. Use `AllowsEveryAsync` when every submitted record must pass. Validate required nonempty inputs separately. Keep already-materialized policy checks in memory when their existing semantics and trusted data permit it.
- For a list of trusted records already read from the database, `AllowedMaterializedIdsAsync` keeps the shared in-memory fast path and batches decisions that need SQL. Prepare shared card actions once per page and pass the authorized IDs to nested partials.
- Compute general Razor gates once. Omit denied controls and data from HTML and AJAX responses. Preserve the shared partial and existing design. Browser state is for presentation and cannot authorize a write.
- No per-row SQL authorization in rendering or bulk workflows. No parallel EF queries on the same context. Preserve exact child-to-parent matches when batching relationship validation.
- Use the record policy on each source of a count or total. For a command that changes child records, check every affected record inside the write path. Render the action from that same set of authorized records.

## Soft-delete and access policy
- A soft-deleted record is nonexistent for ordinary access evaluation. Do not use `IgnoreQueryFilters()` in policy roots, scope queries, record dependencies, authorization batches, or ownership validation. Missing/deleted IDs must deny normal record access, even if a grant is All. Keep the separately authorized recycle-bin and deleted-pre-factor display/production-print exceptions local to those read/restore paths; they must never authorize normal writes. Follow [the central EF Core policy](../efcore-sqlserver/SKILL.md#mandatory-soft-delete-policy).

## Conditions and dependencies

- Declare rules by exact permission key in the shared rule catalog. Keep condition definitions as data and resolve them through registered subject evaluators or typed SQL field bindings. A record condition filters eligible rows. A general capability only indicates that the user may have eligible rows.

- Keep mandatory rules independent of assignment settings. Union complete Scope-and-condition branches. An explicit personal grant replaces role branches, and an explicit deny wins. A raw effective scope is insufficient for decisions involving configured assignment conditions.
- A dependency narrows the source grant. Use a scope requirement for a general dependency and a registered, typed relationship for a record dependency. Resolve transitively. Deny invalid keys, values, links and cycles. Use the same rule plan for direct, SQL and batch evaluation.
- Assignment conditions live on the existing role and personal grant rows. A null configuration inherits the effective permission defaults. Save Custom as nonempty validated groups, or None to skip optional defaults. Permission defaults and added dependencies live on the owning permission. Overlay them in the request snapshot, retain mandatory rules, and verify the whole active graph before saving or restoring. Validate keys, targets, operators and values against the same typed descriptors used by the metadata editor and runtime. Never store executable code or accept an arbitrary property path.
- Use the exact record evaluator for record conditions. Scope-only callers may consume only branches already proven by subject and Scope checks without a record condition. Audit and migrate them before registering a new record binding on an affected operation. Missing or unknown field values cannot satisfy a configurable comparison.
- A verified external customer relationship narrows an effective catalog grant to linked records. It never replaces a missing grant or an explicit deny.
- For create operations, evaluate a canonical proposed record before insertion. Register the proposal's Scope binding with the existing record policy. Reuse typed conditions, assignment composition, related record policies and dependency validation. Build protected fields on the server and recheck write authority near persistence.

## Freshness and mutations

- Effective grants and derived rules live only in the current request or short background operation scope. Do not retain results across requests or subjects. Record decisions are local to the current evaluation. `PreloadAsync` batches background recipients in that operation's scope.
- Keep final server checks for the exact operation, record, and current business state. The CQRS dispatcher compares previously read permissions with a fresh snapshot before a command. It denies a change without replacing in-flight rules. Use `CanCommitAsync` for record actions or `IsWriteAuthorityCurrentAsync` after exact checks at sensitive write boundaries, including direct MVC/service writes. They detect changes before the check. They cannot serialize later revocations across databases.
- In the User database, read current actor grants inside the same transaction for grant mutations. For competing CRM state changes, keep the same record lock or conditional transition across all writers. During external writes, preserve pending mappings for unknown outcomes and reuse their reserved IDs. Finish reconciliation of a confirmed external side effect even if user access subsequently changes.

- Persist grant-editor and bulk-edit before/after history in the same User-database transaction as the grant and owner selections. Include conditions in revisions and history restores. Publish targeted refresh notifications after commit.
- For sensitive notifications and automated assignments, use `AllowedRecipientsAsync` with every source record. A role can nominate candidates. It cannot grant disclosure. Keep persisted task content subject to the source checks at read time.
- For list invalidation, send no record identifiers or content. Reload from the authorized endpoint so revocation removes stale rows. Keep publication audiences separate from the catalog permission that permits reading published content.
- Avoid logging permission payloads, identifiers, private data or SQL parameter values in performance diagnostics.

## Verify

- Compare individual and batch decisions for the same IDs and actions, including a different role with a grant, explicit deny, Own, selected and excluded owners, missing/deleted IDs, dependencies and workflow conditions. Check direct action responses and absence of denied HTML. Verify the effect of changes in a new scope and before a protected mutation.
- Count actual SQL commands and time data retrieval, policy evaluation, and rendering separately on the same fixture. Vary list size and grants. State what was measured and which runtime cases remain unverified. Run the affected tests, Razor build, `check-onion-architecture.py`, and `audit-role-authority.py`. The latter two checks do not establish end-to-end security.
