# 08. Database and EF Core

**Classification:** Mandatory

## Required behavior
Follow efcore-sqlserver. Verify exact schema/context, named DbSets and per-entity Fluent API configurations. Use server-side filters, projections, AsNoTracking for suitable reads, stable paging, parameterized SQL and appropriate transactions/constraints. Measure query plans before indexing.

## Prohibited behavior and exceptions
Avoid N+1, queries in loops, early ToList, arbitrary untranslatable C# in LINQ, unbounded reads and raw user-input concatenation. Migration generation and live SQL changes require explicit approval.

A soft-deleted row is logically nonexistent. The mandatory soft-delete policy in [the EF Core skill](../../efcore-sqlserver/SKILL.md#mandatory-soft-delete-policy) defines the only approved exceptions, the temporary legacy allocation/inventory boundary, and the repository-wide audit. Do not use `IgnoreQueryFilters()` or equivalent bypasses for ordinary queries, authorization, validation or writes. Validate existing child IDs against active children of the same parent and resolve dependent state at deletion.

## Examples
Good: Where(...).Select(...).ToListAsync(ct); bad: load all rows then filter locally.

## Review checklist
- [ ] Verify translation, query count, ordering, cardinality, indexes, foreign keys, precision and transaction boundaries.
- [ ] Record relevant evidence and justified deviations; do not claim an unexecuted check.
