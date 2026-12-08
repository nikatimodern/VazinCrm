---
name: efcore-sqlserver
description: Diagnose, implement, and optimize EF Core LINQ queries, entity relationships, SQL Server mappings, transactions, and migration plans in Vazin CRM.
---

# EF Core and SQL Server

Use for queries, schema mapping, performance, concurrency, and persistence bugs.

## Fluent API organization
- Place each new entity configuration in its own `<Entity>Config.cs` file under the owning Infrastructure module's `Configs/` folder. Follow the structure in `Reports/Configs/` and mirror the folder path in the namespace. For Sepidar purchases, use `Sepidar/Purchases/Configs/`.
- Implement `IEntityTypeConfiguration<TEntity>` and use the owning DbContext's existing configuration discovery. When multiple DbContexts scan the same assembly, restrict discovery as needed so new mappings load only in their owning contexts. Verify the model for both the intended context and any other context sharing discovery.
- For concrete entities queried or written by a feature, declare a named `public DbSet<TEntity> EntityNames { get; set; }` on the owning DbContext, following its existing naming conventions. Use that property for reads and writes in feature code instead of calling `context.Set<TEntity>()`. Keep table and schema mappings in the entity's Fluent API configuration.

## Mandatory soft-delete policy
- For every entity with `IsDeleted`, a row with `IsDeleted = true` is logically nonexistent. Keep EF Core global query filters enabled in ordinary reads, searches, aggregates, reports, permission/ownership checks, validation, workflow and financial locks, and writes.
- Do not use `IgnoreQueryFilters()` or equivalent bypasses (including raw SQL or navigation lookups that reintroduce deleted rows) in ordinary feature code, shared repositories, access policies or subqueries. Verify entity mappings and apply explicit active-row predicates where needed.
- The only approved feature exceptions are the recycle bin (list/restore with full authorization), the explicit pre-factor eye toggle (opt-in deleted pre-factor display only), and reading the linked pre-factor for production-order display/print. Keep bypasses local to those operations, restricted to intended IDs/entity, with active filters on unrelated rows and normal authorization; never propagate them into ordinary writes, approvals or financial locks.
- Existing allocation and inventory/warehouse movement bypasses inherited from `main` are temporarily grandfathered for separate review. Leave them unchanged; do not extend or copy them. No new exception without explicit user approval.
- Validate every non-new submitted child ID against active children of the same parent; reject deleted, nonexistent or foreign IDs. Handle new IDs separately. Resolve deletion-side effects transactionally or prevent invalid deletion rather than reading deleted records.
- Before completing backend changes run `git grep -n -F 'IgnoreQueryFilters' -- '*.cs' '*.cshtml'` across the entire tracked source, compare occurrences with the base branch, review every new/changed call and equivalent bypass, and test affected deleted IDs and exceptions. Report actual verification and gaps; a truncated diff is not a full audit.

## Procedure
1. Identify the exact DbContext and entity mapping (`CRMContextDb` or the appropriate Sepidar context).
2. Keep repository interfaces in `CRM.Core.Domain`, SQL implementations and Fluent API in `CRM.Infrastructures.Sql`; never introduce EF Core dependencies into Domain or the existing ApplicationServices layer. Inspect entity properties, navigation mappings, keys, indexes, and existing migrations before proposing changes.
3. Keep filtering/projection server-side. Verify EF translation; do not embed arbitrary C# string normalization or `int.Parse` in provider queries.
4. For reads, prefer `AsNoTracking()` and targeted `Select`; use `Include` only when entity graph materialization is necessary.
5. Check cardinality, duplicate rows, nullability, N+1 patterns, pagination, and query count.
6. For writes, examine concurrency, idempotency, transaction boundaries, and failure recovery.
7. Verify with a safe query/build/test when possible and explain the generated SQL or query behavior if relevant.

## Guardrails
Never execute SQL writes, migrations, or schema changes without explicit authorization. Do not assume CRM and Sepidar share an atomic transaction. Never guess external table columns.

## Project-wide architecture and change policy
- Whenever CQRS is used, route Commands and Queries through the shared `ICqrsDispatcher`; controllers must not inject or invoke handlers directly. For fully converted controllers, every action must dispatch its operation and the Dispatcher must be the only injected dependency. Follow [the Dispatcher requirement](../crm-backend/SKILL.md#mandatory-dispatcher-for-cqrs).
- Follow the Feature-Based / Vertical Slice CQRS organization defined in `AGENTS.md` for all features: place each request, handler, and operation-specific DTO/result together under `<Feature>/Commands/<Operation>/` or `<Feature>/Queries/<Operation>/`. Do not introduce a `Features` wrapper or a feature-wide `Handlers` folder. Keep shared models in `<Feature>/Dtos` and generic CQRS contracts in `Abstractions/Cqrs`; match namespaces to paths.
- For any new feature that persists data, define its repository interface in `CRM.Core.Domain` and implementation in `CRM.Infrastructures.Sql`; avoid direct DbContext access from new controllers or handlers.
- For new features, consider and suggest CQRS where beneficial, but use the existing `CRM.Core.ApplicationServices` layer; suggest CQRS where beneficial and obtain approval before introducing new CQRS patterns or dependencies.
- Improve code within the requested scope. For broader refactoring, propose affected files, benefits, risks, and a verification plan; wait for explicit approval before proceeding.
