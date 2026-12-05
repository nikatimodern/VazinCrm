#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Carizos.Entities;
using CRM.Core.Domain.Carizos.Enum;
using CRM.Core.Domain.Warehouses.Enums;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Customers.Enum;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Framework.Domain;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

/// <summary>Definitions contain data only. Bindings are the allowlist for condition types and record links.</summary>
internal sealed class PermissionRuleCatalog
{
    internal static PermissionRuleCatalog BuiltIn { get; } = Create();
    private readonly Dictionary<PermissionKey, PermissionRuleDefinition> definitions = [];
    private readonly Dictionary<(Type Record, string Key), ConditionBinding> conditions = [];
    private readonly Dictionary<string, SubjectBinding> subjectConditions = new(StringComparer.Ordinal);
    private readonly Dictionary<(Type Record, string Link), (Type Target, LambdaExpression Selector)> links = [];
    private readonly Dictionary<PermissionKey, PermissionRuleSettings?> configured = [];
    private readonly PermissionRuleCatalog? bindings;

    public PermissionRuleCatalog() { }

    private PermissionRuleCatalog(PermissionRuleCatalog bindings, IReadOnlyDictionary<PermissionKey, string> stored)
    {
        this.bindings = bindings;
        conditions = bindings.conditions;
        subjectConditions = bindings.subjectConditions;
        links = bindings.links;
        foreach (var (key, value) in stored)
        {
            var settings = PermissionRuleStorage.Read(value);
            configured.Add(key, settings != null && bindings.ValidDefaults(key, settings.DefaultGroups) ? settings : null);
        }
    }

    public void Add(PermissionRuleDefinition rule) => definitions.Add(rule.Permission, rule);
    internal PermissionRuleCatalog WithSettings(IReadOnlyDictionary<PermissionKey, string> stored) =>
        stored.Count == 0 ? this : new(this, stored);

    public PermissionRuleDefinition? Find(PermissionKey key)
    {
        var builtIn = (bindings ?? this).definitions.GetValueOrDefault(key);
        if (!configured.TryGetValue(key, out var settings)) return builtIn;
        if (settings == null) return new(key, [new(key, PermissionDependencyKind.AnyScope)], []);
        return new(key, (builtIn?.Dependencies ?? []).Concat(settings.Dependencies).Distinct().ToArray(),
            builtIn?.MandatoryConditions ?? [], settings.DefaultGroups ?? builtIn?.DefaultGroups);
    }

    internal bool BlocksRawScope(PermissionKey key) => configured.TryGetValue(key, out var settings) &&
        (settings == null || settings.Dependencies.Count > 0);

    internal bool ValidDefaults(PermissionKey key, IReadOnlyList<PermissionConditionGroup>? groups) =>
        groups == null || groups.Count == 0 || IsValidConfiguration(key, new(AccessScopes.All, PermissionConditionMode.Custom, groups));

    public void RegisterCondition<T>(PermissionConditionType type, Func<PermissionCondition, Expression<Func<T, bool>>> bind,
        Func<string, bool>? validate = null) where T : BaseEntity
    {
        if (type.Target != PermissionConditionTarget.Record || subjectConditions.ContainsKey(type.Key))
            throw new ArgumentException("Expected a distinct record condition type.", nameof(type));
        conditions.Add((typeof(T), type.Key), new(type, condition => bind(condition), Validator(type, validate)));
    }

    public void RegisterSubjectCondition(PermissionConditionType type, Func<PermissionSubject, PermissionCondition, bool> evaluate,
        Func<string, bool>? validate = null)
    {
        if (type.Target != PermissionConditionTarget.Subject || conditions.Keys.Any(key => key.Key == type.Key))
            throw new ArgumentException("Expected a distinct subject condition type.", nameof(type));
        subjectConditions.Add(type.Key, new(type, evaluate, Validator(type, validate)));
    }

    private static Func<string, bool> Validator(PermissionConditionType type, Func<string, bool>? validate) =>
        validate ?? (value => type.Options.Any(option => option.Value == value));

    public void RegisterRecordLink<TSource, TTarget>(string name, Expression<Func<TSource, Guid?>> selector)
        where TSource : BaseEntity where TTarget : BaseEntity =>
        links.Add((typeof(TSource), name), (typeof(TTarget), selector));

    public bool IsSubjectCondition(PermissionCondition condition) => subjectConditions.ContainsKey(condition.Type);
    public bool CanBindCondition(Type? recordType, PermissionConditionTarget target, PermissionCondition condition) =>
        IsSubjectCondition(condition) == (target == PermissionConditionTarget.Subject) && CanBindCondition(recordType, condition);

    public bool CanBindCondition(Type? type, PermissionCondition condition)
    {
        if (subjectConditions.TryGetValue(condition.Type, out var subject))
            return subject.Type.Operators.Contains(condition.Operator) && subject.Validate(condition.Value);
        return type != null && conditions.TryGetValue((type, condition.Type), out var binding) &&
            binding.Type.Operators.Contains(condition.Operator) && binding.Validate(condition.Value);
    }

    public bool AllowsSubject(PermissionSubject subject, PermissionCondition condition) =>
        !subjectConditions.TryGetValue(condition.Type, out var binding) || binding.Evaluate(subject, condition);

    internal bool SubjectMatches(PermissionSubject subject, IEnumerable<PermissionConditionGroup> groups)
    {
        var alternatives = groups.Where(group => group.Target == PermissionConditionTarget.Subject).ToArray();
        return alternatives.Length == 0 || alternatives.Any(group =>
            group.Conditions.All(condition => AllowsSubject(subject, condition)));
    }

    public Expression<Func<T, bool>> BindCondition<T>(PermissionCondition condition) where T : BaseEntity =>
        (Expression<Func<T, bool>>)conditions[(typeof(T), condition.Type)].Bind(condition);

    public bool HasLink(Type type, string name, Type target) =>
        links.TryGetValue((type, name), out var binding) && binding.Target == target;

    internal IEnumerable<string> LinkNames(Type source, Type target) => links.Where(pair =>
        pair.Key.Record == source && pair.Value.Target == target).Select(pair => pair.Key.Link).Order(StringComparer.Ordinal);

    public IEnumerable<PermissionConditionType> ConditionTypes(Type recordType) =>
        subjectConditions.Values.Select(binding => binding.Type)
            .Concat(conditions.Where(pair => pair.Key.Record == recordType).Select(pair => pair.Value.Type))
            .Where(type => type.IsConfigurable);

    internal PermissionConditionType[] ConditionTypes(PermissionKey key) =>
        subjectConditions.Values.Select(binding => binding.Type)
            .Concat(conditions.Where(pair => pair.Key.Record.Name == key.Entity).Select(pair => pair.Value.Type))
            .Where(type => type.IsConfigurable).OrderBy(type => type.Key, StringComparer.Ordinal).ToArray();

    private bool IsConfigurable(Type? recordType, PermissionCondition condition) =>
        subjectConditions.TryGetValue(condition.Type, out var subject) ? subject.Type.IsConfigurable :
        recordType != null && conditions.TryGetValue((recordType, condition.Type), out var record) && record.Type.IsConfigurable;

    internal bool TryResolveAssignment(PermissionKey key, PermissionAssignment assignment, Type? recordType,
        out IReadOnlyList<PermissionConditionGroup> groups) =>
        PermissionAssignmentRules.TryResolveGroups(assignment, Find(key)?.DefaultGroups ?? [], out groups) &&
        groups.All(group => group.Conditions.All(condition => CanBindCondition(recordType, group.Target, condition) &&
            (assignment.Mode != PermissionConditionMode.Custom || IsConfigurable(recordType, condition))));

    internal bool IsValidConfiguration(PermissionKey key, PermissionAssignment assignment)
    {
        return TryResolveAssignment(key, assignment, RecordType(key), out var groups) &&
            groups.Sum(group => group.Conditions.Count) <= 32;
    }

    internal byte ScopeWithoutRecordConditions(PermissionKey key, PermissionSubject subject,
        IEnumerable<PermissionAssignment> assignments, out bool requiresRecord)
    {
        requiresRecord = false;
        var scope = AccessScopes.None;
        var type = RecordType(key);
        foreach (var assignment in assignments)
        {
            if (!TryResolveAssignment(key, assignment, type, out var groups) || !SubjectMatches(subject, groups)) continue;
            if (groups.Any(group => group.Target == PermissionConditionTarget.Record))
                requiresRecord = true;
            else if (assignment.Scope > scope)
                scope = assignment.Scope;
        }
        return scope;
    }

    private Type? RecordType(PermissionKey key) =>
        conditions.Keys.Select(binding => binding.Record).FirstOrDefault(type => type.Name == key.Entity);

    public Expression<Func<T, Guid?>> RecordLink<T>(string? name) where T : BaseEntity =>
        name == null ? row => row.Id : (Expression<Func<T, Guid?>>)links[(typeof(T), name)].Selector;

    private sealed record ConditionBinding(PermissionConditionType Type, Func<PermissionCondition, LambdaExpression> Bind,
        Func<string, bool> Validate);

    private sealed record SubjectBinding(PermissionConditionType Type, Func<PermissionSubject, PermissionCondition, bool> Evaluate,
        Func<string, bool> Validate);

    public void RegisterEnumField<T, TEnum>(string key, Expression<Func<T, TEnum?>> field, string? label = null)
        where T : BaseEntity where TEnum : struct, Enum
    {
        var options = Enum.GetNames<TEnum>().Select(name => new PermissionConditionOption(name, name)).ToArray();
        var known = Enum.GetValues<TEnum>().Distinct().Select(option => (TEnum?)option).ToArray();
        RegisterCondition<T>(new(key, PermissionConditionTarget.Record, PermissionConditionInput.Choice, options,
            [PermissionConditionOperator.Equal, PermissionConditionOperator.NotEqual], label), condition =>
        {
            var selected = Enum.Parse<TEnum>(condition.Value);
            Expression<Func<TEnum?>> value = () => selected;
            var predicate = condition.Operator == PermissionConditionOperator.Equal
                ? Expression.Equal(field.Body, value.Body)
                : Expression.NotEqual(field.Body, value.Body);
            Expression<Func<TEnum?[]>> allowed = () => known;
            var isKnown = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(TEnum?)], allowed.Body, field.Body);
            return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(isKnown, predicate), field.Parameters);
        });
    }

    public static PermissionRuleCatalog Create()
    {
        var catalog = new PermissionRuleCatalog();
        catalog.RegisterSubjectCondition(new("account-type", PermissionConditionTarget.Subject, PermissionConditionInput.Choice,
            [new("employee", "کارمند"), new("customer", "مشتری"), new("supplier", "تأمین‌کننده"),
                new("external-customer", "مشتری بیرونی")],
            [PermissionConditionOperator.Equal, PermissionConditionOperator.NotEqual], "نوع حساب کاربر"),
            (subject, condition) =>
            {
                var match = condition.Value switch
                {
                    "employee" => subject.IsEmployee,
                    "customer" => subject.IsCustomer,
                    "supplier" => subject.IsSupplier,
                    "external-customer" => subject.IsExternalCustomer,
                    _ => false
                };
                return condition.Operator == PermissionConditionOperator.Equal ? match : !match;
            });
        catalog.RegisterEnumField<Attachment, _AttachType>("attachment-type", row => row._AttachType, "نوع پیوست");
        catalog.RegisterCondition<Attachment>(new("attachment-parent", PermissionConditionTarget.Record,
            PermissionConditionInput.Choice, AttachmentAccessRules.ParentEntities
                .Select(parent => new PermissionConditionOption(parent, parent)).ToArray(),
            [PermissionConditionOperator.Equal, PermissionConditionOperator.NotEqual], "انتیتی والد پیوست"),
            condition =>
            {
                var known = AttachmentAccessRules.KnownTypes;
                var selected = AttachmentAccessRules.TypesForParent(condition.Value);
                return condition.Operator == PermissionConditionOperator.Equal
                    ? row => known.Contains(row._AttachType) && selected.Contains(row._AttachType)
                    : row => known.Contains(row._AttachType) && !selected.Contains(row._AttachType);
            });
        const string dealStatus = "related-deal-financial-status";
        const string accountancyStatus = "accountancy-status";
        catalog.RegisterEnumField<Accountancy, AccStatusEnum>(accountancyStatus, row => row.Status, "وضعیت صورتحساب");
        foreach (var action in new[] { "Edit", "Delete" })
            catalog.Add(new(new("Accountancy", action), [], [],
                [new(PermissionConditionTarget.Record,
                    [new(accountancyStatus, nameof(AccStatusEnum.ثبت_اولیه), PermissionConditionOperator.Equal)]),
                 new(PermissionConditionTarget.Record,
                    [new(accountancyStatus, nameof(AccStatusEnum.رد_شده), PermissionConditionOperator.Equal)])]));

        catalog.RegisterEnumField<Deal, DealFinancialStausEnum>("deal-financial-status",
            row => row.FinancialStatus, "وضعیت مالی سفارش");
        catalog.RegisterEnumField<Customer, RoleTypeEnum>("customer-category",
            row => row.RoleType, "نوع شخص");
        catalog.RegisterRecordLink<Deal, Customer>("customer", row => row.CustomerId);
        catalog.RegisterEnumField<Warehouse, WarehouseType>("warehouse-type", row => row.WarehouseType, "نوع انبار");
        catalog.RegisterRecordLink<WarehouseProduct, Warehouse>("warehouse", row => row.WarehouseId);
        catalog.RegisterEnumField<Carizo, TaskTypeEnum>(
            "carizo-task-type", row => row.TaskType, "نوع فعالیت");
        catalog.RegisterEnumField<WarehouseVoucher, WarehouseVoucherStatusEnum>(
            "warehouse-voucher-status", row => row.Status, "وضعیت حواله");
        catalog.RegisterRecordLink<WarehouseVoucher, Warehouse>("warehouse", row => row.WarehouseId);
        catalog.RegisterEnumField<WarehouseTransaction, WarehouseTransactionTypeEnum>(
            "warehouse-transaction-type", row => row.TransactionType, "نوع گردش انبار");
        catalog.RegisterRecordLink<WarehouseTransaction, WarehouseProduct>("product", row => row.WarehouseProductId);
        catalog.RegisterRecordLink<WarehouseTransaction, WarehouseVoucher>("voucher", row => row.WarehouseVoucherId);
        catalog.RegisterEnumField<PreFactor, DealFinancialStausEnum>(dealStatus,
            row => row.Deal == null ? null : row.Deal.FinancialStatus, "وضعیت مالی معاملهٔ مرتبط");
        const string reassignmentOpen = "expert-reassignment-open";
        catalog.RegisterCondition<PreFactor>(new(reassignmentOpen, PermissionConditionTarget.Record, PermissionConditionInput.Boolean,
            [new("true", "بله")], [PermissionConditionOperator.Equal], IsConfigurable: false),
            _ => row => row.Deal == null || row.Deal.FinancialStatus == DealFinancialStausEnum.تایید_نشده);
        foreach (var action in new[] { "ChangeSalesExpert", "ChangeSupplyExpert" })
            catalog.Add(new(new("PreFactor", action), [new(new("PreFactor", "View"), PermissionDependencyKind.Record)],
                [new(reassignmentOpen, "true", PermissionConditionOperator.Equal)]));

        catalog.Add(new(new("Deal", "ManageFollowUp"),
            [new(new("Deal", "ViewOverdue"), PermissionDependencyKind.Record)], []));
        catalog.Add(new(new("Dashboard", "ViewReports"),
            [new(new("Dashboard", "View"), PermissionDependencyKind.AllScope),
             new(new("Report", "View"), PermissionDependencyKind.AnyScope)], []));
        return catalog;
    }
}
