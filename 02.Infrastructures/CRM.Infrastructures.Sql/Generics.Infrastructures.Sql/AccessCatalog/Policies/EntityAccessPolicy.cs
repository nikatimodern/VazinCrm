#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Framework.Domain;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal interface IEntityAccessPolicy
{
    string Entity { get; }
    bool RequiresView(string action);
    Task<bool> HasAsync(string action, CancellationToken ct);
    Task<bool> HasAnyAsync(string action, CancellationToken ct);
    Task<bool> HasViewAsync(CancellationToken ct);
    Task<bool> HasCapabilityAsync(string action, CancellationToken ct);
    Task<DealOwnerAccess> OwnersAsync(string action, CancellationToken ct);
    Task<bool> CanAsync(string action, Guid id, CancellationToken ct);
    Task<IReadOnlySet<Guid>> AllowedIdsAsync(string action, IEnumerable<Guid> ids, CancellationToken ct);
}

internal interface IRecordPermissionPolicy
{
    Type RecordType { get; }
    IReadOnlyList<PermissionKey> RelatedViews { get; }
    Task<IQueryable<Guid?>> VisibleIdsAsync(string action, CancellationToken ct);
}

internal abstract class CatalogEntityPolicy(AccessPolicyContext context, string entity) : IEntityAccessPolicy
{
    protected AccessPolicyContext Context { get; } = context;
    public string Entity { get; } = entity;
    public virtual bool RequiresView(string action) => action != "View";
    protected string Key(string action) => Entity + "." + action;
    public virtual async Task<bool> HasCapabilityAsync(string action, CancellationToken ct)
    {
        if (action == "View") return await HasViewAsync(ct);
        return (!RequiresView(action) || await HasViewAsync(ct)) && await HasAnyAsync(action, ct);
    }
    public virtual async Task<bool> HasAsync(string action, CancellationToken ct) =>
        await Context.Scopes.GetEffectiveScopeAsync(Context.UserId, Key(action), ct) == AccessScopes.All;
    public virtual async Task<bool> HasAnyAsync(string action, CancellationToken ct) =>
        (await OwnersAsync(action, ct)).AllowedOwnerIds is not { Length: 0 };
    public virtual async Task<bool> HasViewAsync(CancellationToken ct) =>
        await Context.Scopes.GetEffectiveScopeAsync(Context.UserId, Key("View"), ct) != AccessScopes.None;
    public virtual Task<DealOwnerAccess> OwnersAsync(string action, CancellationToken ct) =>
        Context.OwnersAsync(Key(action), () => Context.Scopes.GetDocumentOwnerAccessAsync(Context.UserId, Key(action), ct));
    public virtual Task<IReadOnlySet<Guid>> AllowedIdsAsync(string action, IEnumerable<Guid> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
    public virtual Task<bool> CanAsync(string action, Guid id, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>Catalog-only modules have exact grants but no implicit record-ownership rule.</summary>
internal sealed class CatalogOnlyPolicy(AccessPolicyContext context, string entity, string? independentAction = null)
    : CatalogEntityPolicy(context, entity)
{
    public override bool RequiresView(string action) => action != independentAction && base.RequiresView(action);
    public override Task<DealOwnerAccess> OwnersAsync(string action, CancellationToken ct) =>
        Context.OwnersAsync(Key(action), async () =>
        {
            var scope = await Context.Scopes.GetEffectiveScopeAsync(Context.UserId, Key(action), ct);
            return new DealOwnerAccess(scope == AccessScopes.All ? null : [], []);
        });
}

/// <summary>Shared orchestration. Entity rules supply predicates or relational filters.</summary>
internal class EntityAccessPolicy<T>(AccessPolicyContext context) : CatalogEntityPolicy(context, typeof(T).Name), IRecordPermissionPolicy
    where T : BaseEntity
{
    private readonly Dictionary<string, Task<RecordAccessRule<T>>> rules = new(StringComparer.Ordinal);
    protected virtual IQueryable<T> Records => Context.Database.Set<T>().AsNoTracking();
    protected virtual bool QueryMaterializedRows => false;

    internal EntityPolicyRegistry Registry { get; set; } = null!;
    public Type RecordType => typeof(T);
    public virtual IReadOnlyList<PermissionKey> RelatedViews => [];

    public async Task<IQueryable<Guid?>> VisibleIdsAsync(string action, CancellationToken ct) =>
        (await ApplyAsync(Records, action, ct)).Select(row => (Guid?)row.Id);

    public virtual async Task<IQueryable<T>> ApplyAsync(IQueryable<T> query, string action, CancellationToken ct)
    {
        var key = new PermissionKey(Entity, action);
        if (!Registry.EnterRecordQuery(key)) return query.Where(row => false);
        try
        {
            if (!await Registry.PrerequisitesAsync(Entity, action, ct)) return query.Where(row => false);
            var granted = await Registry.ApplyAssignmentsAsync(this, query, action, ct);
            var restricted = await Registry.ApplyRecordRulesAsync(granted, Entity, action, ct);
            return Registry.RecordQueryHasCycle ? query.Where(row => false) : restricted;
        }
        finally { Registry.LeaveRecordQuery(key); }
    }

    protected virtual async Task<IQueryable<T>> ApplyGrantAsync(IQueryable<T> query, string action, CancellationToken ct)
    {
        if (RequiresView(action)) query = await ApplyActionAsync(query, "View", ct);
        return await ApplyActionAsync(query, action, ct);
    }

    internal Task<IQueryable<T>> ScopeQueryAsync(IQueryable<T> query, string action, CancellationToken ct, bool includeView = true) =>
        includeView ? ApplyGrantAsync(query, action, ct) : ApplyActionAsync(query, action, ct);

    internal virtual Task<bool> AllowsProposedScopeAsync(T row, string action, CancellationToken ct) => Task.FromResult(false);

    internal IQueryable<T> ScopeRecords => Records;
    internal virtual bool RequiresRecordView(string action) => RequiresView(action);
    protected virtual async Task<IQueryable<T>> ApplyActionAsync(IQueryable<T> query, string action, CancellationToken ct) =>
        query.Where((await RuleAsync(action, ct)).Filter);
    protected Task<RecordAccessRule<T>> RuleAsync(string action, CancellationToken ct)
    {
        _ = Context.UserId;
        if (!rules.TryGetValue(action, out var rule)) rules[action] = rule = BuildRuleAsync(action, ct);
        return rule;
    }
    private async Task<RecordAccessRule<T>> BuildRuleAsync(string action, CancellationToken ct) =>
        new(await FilterAsync(action, ct));
    protected virtual async Task<Expression<Func<T, bool>>> FilterAsync(string action, CancellationToken ct) =>
        DocumentOwnerAccessRules.For<T>(await OwnersAsync(action, ct));
    public override async Task<bool> CanAsync(string action, Guid id, CancellationToken ct) =>
        id != Guid.Empty && await (await ApplyAsync(Records.Where(row => row.Id == id), action, ct)).AnyAsync(ct);
    public override async Task<IReadOnlySet<Guid>> AllowedIdsAsync(string action, IEnumerable<Guid> ids, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var allowed = new HashSet<Guid>();
        // Bound SQL parameter counts even for large selections. Never retain record decisions in the policy.
        foreach (var page in ids.Where(id => id != Guid.Empty).Distinct().Chunk(1000))
        {
            var query = await ApplyAsync(Records.Where(row => page.Contains(row.Id)), action, ct);
            allowed.UnionWith(await query.Select(row => row.Id).ToListAsync(ct));
        }
        return allowed;
    }

    public async Task<bool> AllowsAsync(T row, string action, CancellationToken ct)
    {
        if (await NeedsRecordQueryAsync(action, ct))
            return await CanAsync(action, row.Id, ct);
        return await Registry.PrerequisitesAsync(Entity, action, ct) && await AllowsGrantAsync(row, action, ct);
    }

    internal async Task<IReadOnlySet<Guid>> AllowedMaterializedIdsAsync(IReadOnlyList<T> rows, string action, CancellationToken ct)
    {
        var allowed = new HashSet<Guid>();
        if (rows.Count == 0) return allowed;
        if (await NeedsRecordQueryAsync(action, ct)) return await AllowedIdsAsync(action, rows.Select(row => row.Id), ct);
        if (!await Registry.PrerequisitesAsync(Entity, action, ct)) return allowed;
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            if (row.Id != Guid.Empty && await AllowsGrantAsync(row, action, ct)) allowed.Add(row.Id);
        }
        return allowed;
    }

    protected virtual async Task<bool> NeedsRecordQueryAsync(string action, CancellationToken ct) => QueryMaterializedRows ||
        await Registry.HasRecordRulesAsync(Entity, action, ct) || await Registry.HasAssignmentsAsync(Entity, action, ct);

    protected virtual async Task<bool> AllowsGrantAsync(T row, string action, CancellationToken ct)
    {
        if (RequiresView(action) && !(await RuleAsync("View", ct)).Allows(row)) return false;
        return (await RuleAsync(action, ct)).Allows(row);
    }
}

internal sealed class ExpressionEntityPolicy<T>(AccessPolicyContext context,
    Func<DealOwnerAccess, string, Expression<Func<T, bool>>> filter, bool queryRows = false, bool allowProposedScope = false)
    : EntityAccessPolicy<T>(context) where T : BaseEntity
{
    protected override bool QueryMaterializedRows => queryRows;
    internal override async Task<bool> AllowsProposedScopeAsync(T row, string action, CancellationToken ct) =>
        allowProposedScope && (await RuleAsync(action, ct)).Allows(row);
    protected override async Task<Expression<Func<T, bool>>> FilterAsync(string action, CancellationToken ct) =>
        filter(await OwnersAsync(action, ct), action);
}
