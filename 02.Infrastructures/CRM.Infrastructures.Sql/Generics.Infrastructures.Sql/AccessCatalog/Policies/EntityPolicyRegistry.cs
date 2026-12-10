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
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Orders.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.Checks.Entities;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Transfers.Entities;
using CRM.Core.Domain.Contracts.Entities;
using CRM.Core.Domain.CallRecordings.Entities;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Framework.Domain;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

/// <summary>Explicit composition of reviewed policies. Unknown entities/types always deny.</summary>
internal sealed class EntityPolicyRegistry
{
    private readonly Dictionary<string, IEntityAccessPolicy> entities = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, object> records = [];
    private readonly HashSet<string> warehouseEntities = new(StringComparer.Ordinal);
    private readonly HashSet<string> excelEntities = new(StringComparer.Ordinal);
    public AccountancyEntityPolicy Accountancy { get; }
    public PreFactorEntityPolicy PreFactors { get; }
    public WarehouseEntityPolicies Warehouses { get; }
    public IReadOnlyCollection<string> Entities => entities.Keys;

    private PermissionRuleCatalog rules;
    private bool rulesLoaded;
    private readonly AccessPolicyContext context;
    private EntityPolicyRegistry? origin;
    private readonly HashSet<PermissionKey> evaluating = [];
    private readonly Dictionary<PermissionKey, bool> definitionsValid = [];
    private readonly HashSet<PermissionKey> recordPath = [];
    private bool recordCycle;

    internal bool EnterRecordQuery(PermissionKey key)
    {
        if (origin != null) return origin.EnterRecordQuery(key);
        if (recordPath.Add(key)) return true;
        recordCycle = true;
        return false;
    }

    internal bool RecordQueryHasCycle => origin?.RecordQueryHasCycle ?? recordCycle;

    internal void LeaveRecordQuery(PermissionKey key)
    {
        if (origin != null) { origin.LeaveRecordQuery(key); return; }
        recordPath.Remove(key);
        if (recordPath.Count == 0) recordCycle = false;
    }

    public EntityPolicyRegistry(AccessPolicyContext context, ISalesDocumentAccess sales, PermissionRuleCatalog? rules = null)
    {
        this.context = context;
        this.rules = rules ?? PermissionRuleCatalog.BuiltIn;
        Register(new CustomerEntityPolicy(context));
        Register(new DealEntityPolicy(context));
        PreFactors = new PreFactorEntityPolicy(context, sales);
        Register(PreFactors, excel: true);
        Register(new FactorEntityPolicy(context, sales), excel: true);
        Register(new ExpressionEntityPolicy<OrderHead>(context, OrderHeadAccessRules.For));
        Register(new SupplyEntityPolicy(context));
        Register(new EntityAccessPolicy<SupplyFactor>(context));
        Accountancy = new AccountancyEntityPolicy(context);
        Register(Accountancy, excel: true);
        Register(new ExpressionEntityPolicy<RequestAmount>(context, RequestAmountAccessRules.For));
        Register(new EntityAccessPolicy<Payment>(context));
        Register(new EntityAccessPolicy<BankAccount>(context));
        Register(new EntityAccessPolicy<Checkbook>(context));
        Register(new EntityAccessPolicy<Check>(context));
        Register(new EntityAccessPolicy<Transfer>(context));
        Register(new ExpressionEntityPolicy<Cashier>(context, CashierAccessRules.For));
        Register(new EntityAccessPolicy<Cash>(context));
        Register(new EntityAccessPolicy<BaseCash>(context));
        Register(new EntityAccessPolicy<BaseCenterCash>(context));
        Register(new EntityAccessPolicy<CashGroup>(context));
        Register(new EntityAccessPolicy<Contract>(context));
        Register(new AttachmentEntityPolicy(context));
        Register(new AgentEntityPolicy(context, this));
        Register(new ContactEntityPolicy(context, this));
        Register(new ReportEntityPolicy(context, this));
        Register(new CarizoEntityPolicy(context, this));
        Register(new ExpressionEntityPolicy<CallRecording>(context, CallRecordingAccessRules.For, queryRows: true, allowProposedScope: true));

        Warehouses = new WarehouseEntityPolicies(context, this);
        Register(new WarehouseRecordPolicy<Warehouse>(context, Warehouses.WarehousesAsync), warehouse: true);
        Register(new WarehouseRecordPolicy<WarehouseProduct>(context, Warehouses.ProductsAsync,
            [new("Warehouse", "View")], Warehouses.ProposedProductAsync), warehouse: true);
        Register(new WarehouseRecordPolicy<WarehouseTransaction>(context, Warehouses.TransactionsAsync,
            [new("Warehouse", "View"), new("WarehouseProduct", "View"), new("WarehouseVoucher", "View")],
            Warehouses.ProposedTransactionAsync), warehouse: true);
        Register(new WarehouseRecordPolicy<WarehouseVoucher>(context, Warehouses.VouchersAsync,
            [new("Warehouse", "View"), new("WarehouseProduct", "View")], Warehouses.ProposedVoucherAsync), warehouse: true);

        foreach (var entity in new[] { "ASetting", "Company", "BaseItem", "BaseDescription", "Product", "ProductGroup",
            "ProductAmount", "QualityControl", "QualityControlQuestion", "LogSystem", "SystemWarning",
            "ExternalSoftware", "ExternalMapping", "SentSms", "ReceivedSms", "Chat", "Email" })
            entities.Add(entity, new CatalogOnlyPolicy(context, entity));
        entities.Add("ReleaseNote", new CatalogOnlyPolicy(context, "ReleaseNote", "ReadPublished"));
        entities.Add("Dashboard", new DashboardEntityPolicy(context, this));
    }
    private void Register<T>(EntityAccessPolicy<T> policy, bool warehouse = false, bool excel = false) where T : BaseEntity
    {
        policy.Registry = this;
        entities.Add(policy.Entity, policy);
        records.Add(typeof(T), policy);
        if (warehouse) warehouseEntities.Add(policy.Entity);
        if (excel) excelEntities.Add(policy.Entity);
    }
    public bool IsWarehousePolicy(string entity) => warehouseEntities.Contains(entity);
    public bool SupportsExcelExport(string entity) => excelEntities.Contains(entity);
    public Task<bool> HasAsync(string entity, string action, CancellationToken ct) =>
        CheckAsync(entity, action, (policy, key) => policy.HasAsync(key, ct), ct, requireUnrestrictedBranch: true);
    public Task<bool> HasAnyAsync(string entity, string action, CancellationToken ct) =>
        (entity is "Accountancy" or "Attachment") && action == "View" ? HasViewAsync(entity, ct) :
        CheckAsync(entity, action, (policy, key) => policy.HasAnyAsync(key, ct), ct);
    internal Task<bool> HasGeneralAccountancyViewAsync(CancellationToken ct) =>
        CheckAsync("Accountancy", "View", (policy, key) => policy.HasAnyAsync(key, ct), ct);
    public async Task<bool> HasViewAsync(string entity, CancellationToken ct)
    {
        if (entity == "Attachment")
        {
            foreach (var type in AttachmentAccessRules.KnownTypes.Where(AttachmentAccessRules.HasIndependentPermission))
                if (await HasAnyAsync(entity, AttachmentAccessRules.Permission("View", type), ct)) return true;
            foreach (var parent in AttachmentAccessRules.KnownTypes.Where(type => !AttachmentAccessRules.HasIndependentPermission(type))
                         .Select(AttachmentAccessRules.ParentEntity).OfType<string>().Distinct(StringComparer.Ordinal))
                if (await HasViewAsync(parent, ct)) return true;
            return false;
        }
        if (entity != "Accountancy")
            return await CheckAsync(entity, "View", (policy, _) => policy.HasViewAsync(ct), ct);
        if (await HasGeneralAccountancyViewAsync(ct)) return true;
        foreach (var permission in AccountancyViewAccessRules.Permissions)
            if (await HasAnyAsync(entity, permission.Action, ct)) return true;
        return false;
    }
    public Task<bool> HasCapabilityAsync(string entity, string action, CancellationToken ct) =>
        (entity is "Accountancy" or "Attachment") && action == "View" ? HasViewAsync(entity, ct) :
        CheckAsync(entity, action, (policy, key) => policy.HasCapabilityAsync(key, ct), ct, requireView: true);

    private async Task<AccessSnapshot> SnapshotAsync(CancellationToken ct)
    {
        var snapshot = await context.Scopes.GetSnapshotAsync(context.UserId, ct);
        if (!rulesLoaded)
        {
            rules = rules.WithSettings(snapshot.Rules.Settings);
            rulesLoaded = true;
        }
        return snapshot;
    }

    internal async Task<bool> HasAssignmentsAsync(string entity, string action, CancellationToken ct) =>
        (await SnapshotAsync(ct)).AssignmentBranches(entity + "." + action) != null;

    private EntityPolicyRegistry Project(AccessSnapshot snapshot, PermissionKey key, byte scope, byte? view = null)
    {
        var projected = context.Project(snapshot.ProjectScopes(key.ToString(), scope,
            view.HasValue ? key.Entity + ".View" : null, view ?? AccessScopes.None));
        return new(projected, new SalesDocumentAccess(projected.Scopes), rules) { origin = origin ?? this, rulesLoaded = true };
    }

    private async Task<bool> CheckAsync(string entity, string action, Func<IEntityAccessPolicy, string, Task<bool>> check,
        CancellationToken ct, bool requireUnrestrictedBranch = false, bool requireView = false)
    {
        // Retired attachment keys must not grant capabilities before SQL cleanup.
        if (entity == "Attachment" && !AttachmentAccessRules.TryParsePermission(action, out _, out _))
            return false;
        if (!entities.TryGetValue(entity, out var policy) || !await PrerequisitesAsync(entity, action, ct)) return false;
        var key = new PermissionKey(entity, action);
        if (requireUnrestrictedBranch && (HasMandatoryRecordRules(key) || InheritedView(key) is { } inherited && HasMandatoryRecordRules(inherited)))
            return false;
        var snapshot = await SnapshotAsync(ct);
        if (snapshot.AssignmentBranches(key.ToString()) is not { } assignments) return await check(policy, action);
        var viewKey = new PermissionKey(entity, "View");
        if (policy.RequiresView(action) && (requireView || snapshot.AssignmentBranches(viewKey.ToString()) != null))
        {
            var allowedView = requireUnrestrictedBranch ? await HasAsync(entity, "View", ct) : await HasViewAsync(entity, ct);
            if (!allowedView) return false;
        }
        byte? view = requireView ? ViableScope(viewKey, snapshot, policy) : null;
        foreach (var scope in EligibleAssignments(key, snapshot, policy, assignments)
            .Where(item => !requireUnrestrictedBranch || item.Groups.All(group => group.Target != PermissionConditionTarget.Record))
            .Select(item => item.Scope).Distinct())
            if (await check(Project(snapshot, key, scope, view).entities[entity], action)) return true;
        return false;
    }

    private IEnumerable<(byte Scope, IReadOnlyList<PermissionConditionGroup> Groups)> EligibleAssignments(PermissionKey key,
        AccessSnapshot snapshot, IEntityAccessPolicy policy, IReadOnlyList<PermissionAssignment> assignments)
    {
        foreach (var assignment in assignments)
            if (rules.TryResolveAssignment(key, assignment, (policy as IRecordPermissionPolicy)?.RecordType, out var groups) &&
                rules.SubjectMatches(snapshot.Subject, groups))
                yield return (assignment.Scope, groups);
    }

    private byte ViableScope(PermissionKey key, AccessSnapshot snapshot, IEntityAccessPolicy policy) =>
        snapshot.AssignmentBranches(key.ToString()) is { } assignments
            ? EligibleAssignments(key, snapshot, policy, assignments).Select(item => item.Scope).DefaultIfEmpty(AccessScopes.None).Max()
            : snapshot.Scope(key.ToString());

    internal async Task<IQueryable<T>> ApplyAssignmentsAsync<T>(EntityAccessPolicy<T> policy, IQueryable<T> query,
        string action, CancellationToken ct) where T : BaseEntity
    {
        var key = new PermissionKey(policy.Entity, action);
        var snapshot = await SnapshotAsync(ct);
        if (snapshot.AssignmentBranches(key.ToString()) is not { } assignments)
            return await policy.ScopeQueryAsync(query, action, ct);

        if (policy.RequiresRecordView(action))
        {
            var visible = await policy.VisibleIdsAsync("View", ct);
            query = query.Where(row => visible.Contains(row.Id));
        }

        IQueryable<Guid>? visibleIds = null;
        foreach (var (scope, groups) in EligibleAssignments(key, snapshot, policy, assignments))
        {
            var projected = (EntityAccessPolicy<T>)Project(snapshot, key, scope).entities[key.Entity];
            var scoped = await projected.ScopeQueryAsync(policy.ScopeRecords, action, ct, includeView: false);
            var records = groups.Where(group => group.Target == PermissionConditionTarget.Record).ToArray();
            if (records.Length > 0)
                scoped = scoped.Where(PermissionAssignmentRules.Compose<T>(
                    [new(scope, PermissionConditionMode.Custom, records)], [], _ => row => true,
                    (_, condition) => rules.BindCondition<T>(condition)).Filter);
            var ids = scoped.Select(row => row.Id);
            visibleIds = visibleIds == null ? ids : visibleIds.Union(ids);
        }
        return visibleIds == null ? query.Where(row => false) : query.Where(row => visibleIds.Contains(row.Id));
    }

    // Contextual View changes only the owner predicate. Grant branches, subject and
    // record conditions, mandatory dependencies and the parent's View are retained.
    internal async Task<IQueryable<T>> ApplyLinkedViewAsync<T, TParent>(
        IQueryable<T> query, IQueryable<TParent> parents,
        Expression<Func<T, Guid?>> parentId, CancellationToken ct, string viewAction = "View")
        where T : BaseEntity where TParent : BaseEntity
    {
        var key = new PermissionKey(typeof(T).Name, viewAction);
        if (!records.ContainsKey(typeof(T)) || !records.ContainsKey(typeof(TParent)) ||
            !EnterRecordQuery(key)) return query.Where(row => false);
        try
        {
            var canView = key.Entity == "Accountancy"
                ? key.Action == "View" ? await HasGeneralAccountancyViewAsync(ct) : await HasAnyAsync(key.Entity, key.Action, ct)
                : await HasViewAsync(key.Entity, ct);
            if (!canView) return query.Where(row => false);
            var snapshot = await SnapshotAsync(ct);
            if (snapshot.AssignmentBranches(key.ToString()) is { } assignments)
            {
                var policy = entities[key.Entity];
                IQueryable<Guid>? permitted = null;
                var unrestrictedConditions = false;
                foreach (var (scope, groups) in EligibleAssignments(key, snapshot, policy, assignments))
                {
                    if (scope == AccessScopes.None) continue;
                    var recordGroups = groups.Where(group => group.Target == PermissionConditionTarget.Record).ToArray();
                    if (recordGroups.Length == 0)
                    {
                        unrestrictedConditions = true;
                        break;
                    }
                    var ids = query.Where(PermissionAssignmentRules.Compose<T>(
                        [new(scope, PermissionConditionMode.Custom, recordGroups)], [], _ => row => true,
                        (_, condition) => rules.BindCondition<T>(condition)).Filter).Select(row => row.Id);
                    permitted = permitted == null ? ids : permitted.Union(ids);
                }
                if (!unrestrictedConditions)
                {
                    if (permitted == null) return query.Where(row => false);
                    query = query.Where(row => permitted.Contains(row.Id));
                }
            }

            var visibleParents = (await ApplyAsync(parents, "View", ct)).Select(row => (Guid?)row.Id);
            var linked = Expression.Call(typeof(Queryable), nameof(Queryable.Contains), [typeof(Guid?)],
                visibleParents.Expression, parentId.Body);
            query = query.Where(Expression.Lambda<Func<T, bool>>(linked, parentId.Parameters));
            query = await ApplyRecordRulesAsync(query, key.Entity, key.Action, ct);
            return RecordQueryHasCycle ? query.Where(row => false) : query;
        }
        finally { LeaveRecordQuery(key); }
    }

    private PermissionKey? InheritedView(PermissionKey key) =>
        entities.TryGetValue(key.Entity, out var policy) && policy.RequiresView(key.Action) &&
        rules.Find(new(key.Entity, "View")) != null ? new(key.Entity, "View") : null;

    internal async Task<bool> HasRecordRulesAsync(string entity, string action, CancellationToken ct)
    {
        await SnapshotAsync(ct);
        var key = new PermissionKey(entity, action);
        return (entity == "OrderHead" && action != "View") ||
            HasRecordRules(key) || InheritedView(key) is { } view && HasRecordRules(view);
    }

    private bool HasRecordRules(PermissionKey key) =>
        HasMandatoryRecordRules(key) || rules.Find(key)?.DefaultGroups?.Any(group => group?.Target == PermissionConditionTarget.Record) == true;

    private bool HasMandatoryRecordRules(PermissionKey key) => rules.Find(key) is { } rule &&
        (rule.MandatoryConditions.Any(condition => !rules.IsSubjectCondition(condition)) ||
         rule.Dependencies.Any(dependency => dependency.Kind == PermissionDependencyKind.Record));

    internal async Task<bool> PrerequisitesAsync(string entity, string action, CancellationToken ct)
    {
        var snapshot = await SnapshotAsync(ct);
        var key = new PermissionKey(entity, action);
        var rule = rules.Find(key);
        var inherited = InheritedView(key);
        if (rule == null && inherited == null) return true;
        if (!definitionsValid.TryGetValue(key, out var valid))
            definitionsValid[key] = valid = RuleDepth(key, [], new(), null) > 0;
        if (!valid || !evaluating.Add(key)) return false;
        try
        {
            if (inherited is { } view && !await HasViewAsync(view.Entity, ct)) return false;
            if (rule == null) return true;
            if (ViableScope(key, snapshot, entities[key.Entity]) == AccessScopes.None ||
                !rule.MandatoryConditions.All(condition => rules.AllowsSubject(snapshot.Subject, condition))) return false;
            if (snapshot.AssignmentBranches(key.ToString()) == null && !rules.SubjectMatches(snapshot.Subject, rule.DefaultGroups ?? [])) return false;
            foreach (var dependency in rule.Dependencies)
            {
                var target = dependency.Target;
                if (!snapshot.Permissions.ContainsKey(target.ToString())) return false;
                var allowed = dependency.Kind == PermissionDependencyKind.AllScope
                    ? await HasAsync(target.Entity, target.Action, ct)
                    : await HasCapabilityAsync(target.Entity, target.Action, ct);
                if (!allowed) return false;
            }
            return true;
        }
        finally { evaluating.Remove(key); }
    }

    internal bool AcceptsRule(PermissionKey key) => entities.ContainsKey(key.Entity);

    internal bool ValidatesRuleGraph(IReadOnlySet<PermissionKey> activeKeys, IEnumerable<PermissionKey> configuredKeys)
    {
        var depths = new Dictionary<PermissionKey, int>();
        return configuredKeys.All(key => RuleDepth(key, [], depths, activeKeys) > 0);
    }

    internal PermissionDependency[] DependencyChoices(PermissionKey source, IEnumerable<PermissionKey> activeKeys)
    {
        if (!entities.TryGetValue(source.Entity, out var sourcePolicy)) return [];
        var choices = new List<PermissionDependency>();
        foreach (var target in activeKeys.Where(key => key != source && AcceptsRule(key)).OrderBy(key => key.ToString(), StringComparer.Ordinal))
        {
            choices.Add(new(target, PermissionDependencyKind.AnyScope));
            choices.Add(new(target, PermissionDependencyKind.AllScope));
            if (sourcePolicy is not IRecordPermissionPolicy from || entities[target.Entity] is not IRecordPermissionPolicy to) continue;
            if (source.Entity == target.Entity) choices.Add(new(target, PermissionDependencyKind.Record));
            choices.AddRange(rules.LinkNames(from.RecordType, to.RecordType).Select(link => new PermissionDependency(target, PermissionDependencyKind.Record, link)));
        }
        return choices.ToArray();
    }

    internal bool InheritsView(PermissionKey key) => entities.TryGetValue(key.Entity, out var policy) && policy.RequiresView(key.Action);

    internal IReadOnlyList<PermissionKey> RelatedViews(PermissionKey key) =>
        (entities.GetValueOrDefault(key.Entity) as IRecordPermissionPolicy)?.RelatedViews ?? [];

    private int RuleDepth(PermissionKey key, HashSet<PermissionKey> path, Dictionary<PermissionKey, int> depths,
        IReadOnlySet<PermissionKey>? activeKeys)
    {
        if (!entities.TryGetValue(key.Entity, out var entity) || string.IsNullOrWhiteSpace(key.Action) ||
            activeKeys?.Contains(key) == false || path.Count >= 32 || path.Contains(key)) return 0;
        if (depths.TryGetValue(key, out var known)) return known + path.Count <= 32 ? known : 0;
        path.Add(key);
        try
        {
            var source = entity as IRecordPermissionPolicy;
            var rule = rules.Find(key);
            IEnumerable<PermissionKey> inputs = [];
            if (rule != null)
            {
                if (!rule.MandatoryConditions.All(condition => rules.CanBindCondition(source?.RecordType, condition)) ||
                    !ValidDefaults(rule, source?.RecordType) ||
                    !rule.Dependencies.All(dependency => IsValidDependency(key, source, dependency))) return 0;
                inputs = rule.Dependencies.Select(dependency => dependency.Target);
            }
            if (InheritedView(key) is { } view) inputs = inputs.Append(view);
            if (source != null) inputs = inputs.Concat(source.RelatedViews.Where(input => rules.Find(input) != null));
            var max = 0;
            foreach (var input in inputs.Distinct())
            {
                var depth = RuleDepth(input, path, depths, activeKeys);
                if (depth == 0) return 0;
                max = Math.Max(max, depth);
            }
            return depths[key] = max + 1;
        }
        finally { path.Remove(key); }
    }

    private bool ValidDefaults(PermissionRuleDefinition rule, Type? recordType) =>
        PermissionAssignmentRules.TryResolveGroups(new(AccessScopes.All, PermissionConditionMode.InheritDefault),
            rule.DefaultGroups ?? [], out var groups) &&
        groups.All(group => group.Conditions.All(condition => rules.CanBindCondition(recordType, group.Target, condition)));

    private bool IsValidDependency(PermissionKey key, IRecordPermissionPolicy? source, PermissionDependency dependency)
    {
        if (!Enum.IsDefined(dependency.Kind)) return false;
        if (dependency.Kind != PermissionDependencyKind.Record) return dependency.Link == null;
        return source != null && entities.TryGetValue(dependency.Target.Entity, out var policy) && policy is IRecordPermissionPolicy target &&
            (dependency.Link == null ? key.Entity == dependency.Target.Entity : rules.HasLink(source.RecordType, dependency.Link, target.RecordType));
    }

    internal async Task<IQueryable<T>> ApplyRecordRulesAsync<T>(IQueryable<T> query, string entity, string action, CancellationToken ct)
        where T : BaseEntity
    {
        var key = new PermissionKey(entity, action);
        // Financial closure is a mandatory business constraint, outside editable grants/rules.
        if (typeof(T) == typeof(CRM.Core.Domain.Orders.Entities.OrderHead) && action != "View")
            query = (IQueryable<T>)CRM.Infrastructures.Sql.Orders.Repositories.OrderFinancialLock.Unlocked(
                (IQueryable<CRM.Core.Domain.Orders.Entities.OrderHead>)query, context.Database);
        var snapshot = await SnapshotAsync(ct);
        if (InheritedView(key) is { } view && snapshot.AssignmentBranches(view.ToString()) == null)
            query = await ApplyRecordRulesAsync(query, view.Entity, view.Action, ct);
        if (rules.Find(key) is not { } rule) return query;
        foreach (var mandatory in rule.MandatoryConditions.Where(value => !rules.IsSubjectCondition(value)))
            query = query.Where(rules.BindCondition<T>(mandatory));

        // All existing assignments inherit the same optional defaults. Scope and subject gates already ran.
        var defaults = rule.DefaultGroups?.Where(group => group.Target == PermissionConditionTarget.Record).ToArray();
        if (defaults is { Length: > 0 } && snapshot.AssignmentBranches(key.ToString()) == null)
            query = query.Where(PermissionAssignmentRules.Compose<T>(
                [new(AccessScopes.All, PermissionConditionMode.InheritDefault)], defaults,
                _ => row => true, (_, condition) => rules.BindCondition<T>(condition)).Filter);
        foreach (var dependency in rule.Dependencies.Where(value => value.Kind == PermissionDependencyKind.Record))
        {
            var target = (IRecordPermissionPolicy)entities[dependency.Target.Entity];
            var ids = await target.VisibleIdsAsync(dependency.Target.Action, ct);
            var selector = rules.RecordLink<T>(dependency.Link);
            var membership = Expression.Call(typeof(Queryable), nameof(Queryable.Contains), [typeof(Guid?)], ids.Expression, selector.Body);
            query = query.Where(Expression.Lambda<Func<T, bool>>(membership, selector.Parameters));
        }
        return query;
    }
    public async Task<bool> AllowsProposedAsync<T>(T proposed, string action, CancellationToken ct) where T : BaseEntity
    {
        if (proposed.Id != Guid.Empty || !records.TryGetValue(typeof(T), out var policy)) return false;
        var typed = (EntityAccessPolicy<T>)policy;
        if (proposed is Attachment attachment)
        {
            if (!AttachmentAccessRules.HasIndependentPermission(attachment._AttachType))
                return await ((AttachmentEntityPolicy)policy).AllowsInheritedProposalAsync(attachment, action, false, ct);
            if (AttachmentAccessRules.IsOperation(action)) action = AttachmentAccessRules.Permission(action, attachment._AttachType);
            if (!AttachmentAccessRules.TryParsePermission(action, out var operation, out var type) || type != attachment._AttachType)
                return false;
            if (operation != "View" && !await AllowsProposedAsync(typed, proposed,
                AttachmentAccessRules.Permission("View", attachment._AttachType), [], ct)) return false;
        }
        return await AllowsProposedAsync(typed, proposed, action, [], ct);
    }

    internal Task<bool> AllowsNewParentAttachmentAsync(Attachment attachment, CancellationToken ct) =>
        AttachmentAccessRules.HasIndependentPermission(attachment._AttachType)
            ? AllowsProposedAsync(attachment, "Create", ct)
            : ((AttachmentEntityPolicy)records[typeof(Attachment)]).AllowsInheritedProposalAsync(attachment, "Create", true, ct);

    private async Task<bool> AllowsProposedAsync<T>(EntityAccessPolicy<T> policy, T proposed, string action,
        HashSet<PermissionKey> path, CancellationToken ct) where T : BaseEntity
    {
        var key = new PermissionKey(policy.Entity, action);
        if (!path.Add(key)) return false;
        try
        {
            if (!await PrerequisitesAsync(key.Entity, action, ct)) return false;
            if (policy.RequiresRecordView(action) && !await AllowsProposedAsync(policy, proposed, "View", path, ct))
                return false;
            var rule = rules.Find(key);
            if (rule != null)
            {
                foreach (var mandatory in rule.MandatoryConditions.Where(condition => !rules.IsSubjectCondition(condition)))
                    if (!rules.BindCondition<T>(mandatory).Compile()(proposed)) return false;
                foreach (var dependency in rule.Dependencies.Where(dependency => dependency.Kind == PermissionDependencyKind.Record))
                {
                    if (dependency.Link == null)
                    {
                        if (!await AllowsProposedAsync(policy, proposed, dependency.Target.Action, path, ct)) return false;
                        continue;
                    }
                    var linkedId = rules.RecordLink<T>(dependency.Link).Compile()(proposed);
                    if (linkedId is not Guid id || !await CanAsync(dependency.Target.Entity, dependency.Target.Action, id, ct))
                        return false;
                }
            }

            var snapshot = await SnapshotAsync(ct);
            var assignments = snapshot.AssignmentBranches(key.ToString()) ??
                [new(snapshot.Scope(key.ToString()), PermissionConditionMode.InheritDefault)];
            foreach (var (scope, groups) in EligibleAssignments(key, snapshot, policy, assignments))
            {
                if (scope == AccessScopes.None) continue;
                var recordGroups = groups.Where(group => group.Target == PermissionConditionTarget.Record).ToArray();
                var condition = PermissionAssignmentRules.Compose<T>(
                    [new(scope, PermissionConditionMode.InheritDefault)], recordGroups,
                    _ => _ => true, (_, value) => rules.BindCondition<T>(value));
                if (!condition.Filter.Compile()(proposed)) continue;
                var projected = (EntityAccessPolicy<T>)Project(snapshot, key, scope).entities[key.Entity];
                if (await projected.AllowsProposedScopeAsync(proposed, action, ct)) return true;
            }
            return false;
        }
        finally { path.Remove(key); }
    }

    public Task<IReadOnlySet<Guid>> AllowedIdsAsync(string entity, string action, IEnumerable<Guid> ids, CancellationToken ct) =>
        !string.IsNullOrWhiteSpace(entity) && !string.IsNullOrWhiteSpace(action) && entities.TryGetValue(entity, out var policy)
            ? policy.AllowedIdsAsync(action, ids, ct)
            : Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
    public Task<bool> CanAsync(string entity, string action, Guid id, CancellationToken ct) =>
        id != Guid.Empty && entities.TryGetValue(entity, out var policy) ? policy.CanAsync(action, id, ct) : Task.FromResult(false);
    public Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity =>
        records.TryGetValue(typeof(T), out var policy) ? ((EntityAccessPolicy<T>)policy).ApplyAsync(query, action, ct) :
            Task.FromResult(query.Where(row => false));
    internal Task<IQueryable<T>> ApplyRelatedAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity =>
        (origin ?? this).ApplyAsync(query, action, ct);
    public Task<bool> AllowsAsync<T>(T row, string action, CancellationToken ct) where T : BaseEntity =>
        records.TryGetValue(typeof(T), out var policy) ? ((EntityAccessPolicy<T>)policy).AllowsAsync(row, action, ct) : Task.FromResult(false);
    public Task<IReadOnlySet<Guid>> AllowedMaterializedIdsAsync<T>(IReadOnlyList<T> rows, string action, CancellationToken ct) where T : BaseEntity =>
        records.TryGetValue(typeof(T), out var policy) ? ((EntityAccessPolicy<T>)policy).AllowedMaterializedIdsAsync(rows, action, ct) :
            Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
    public Task<DealOwnerAccess> OwnersAsync(string permission, CancellationToken ct)
    {
        var dot = permission.IndexOf('.');
        return dot > 0 && entities.TryGetValue(permission[..dot], out var policy)
            ? policy.OwnersAsync(permission[(dot + 1)..], ct) : Task.FromResult(new DealOwnerAccess([], []));
    }

    internal async Task<IReadOnlyList<DealOwnerAccess>> DestinationOwnersAsync(string entity, string action, CancellationToken ct)
    {
        if (!entities.TryGetValue(entity, out var policy) || !await PrerequisitesAsync(entity, action, ct)) return [];
        var key = new PermissionKey(entity, action);
        if (HasMandatoryRecordRules(key)) return [];
        var snapshot = await SnapshotAsync(ct);
        if (snapshot.AssignmentBranches(key.ToString()) is not { } assignments) return [await policy.OwnersAsync(action, ct)];
        var owners = new List<DealOwnerAccess>();
        foreach (var scope in EligibleAssignments(key, snapshot, policy, assignments)
            .Where(item => item.Groups.All(group => group.Target != PermissionConditionTarget.Record)).Select(item => item.Scope).Distinct())
            owners.Add(await Project(snapshot, key, scope).entities[entity].OwnersAsync(action, ct));
        return owners;
    }
}
