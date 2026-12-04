#nullable enable
using System.Collections.Generic;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public sealed record PermissionKey(string Entity, string Action)
{
    public override string ToString() => Entity + "." + Action;
}

public enum PermissionDependencyKind { AnyScope, AllScope, Record }

public sealed record PermissionDependency(PermissionKey Target, PermissionDependencyKind Kind, string? Link = null);

public enum PermissionConditionInput { Choice, Text, Number, Boolean }
public enum PermissionConditionTarget { Subject, Record }
public enum PermissionConditionOperator { Equal, NotEqual }

public readonly record struct PermissionSubject(bool IsEmployee, bool IsCustomer, bool IsSupplier, bool IsExternalCustomer);

public sealed record PermissionConditionOption(string Value, string Label);
public sealed record PermissionConditionType(string Key, PermissionConditionTarget Target, PermissionConditionInput Input,
    IReadOnlyList<PermissionConditionOption> Options, IReadOnlyList<PermissionConditionOperator> Operators, string? Label = null,
    bool IsConfigurable = true);
public sealed record PermissionCondition(string Type, string Value, PermissionConditionOperator Operator);

public sealed record PermissionRuleDefinition(PermissionKey Permission, IReadOnlyList<PermissionDependency> Dependencies,
    IReadOnlyList<PermissionCondition> MandatoryConditions, IReadOnlyList<PermissionConditionGroup>? DefaultGroups = null);

public sealed record PermissionRuleSettings(IReadOnlyList<PermissionConditionGroup>? DefaultGroups,
    IReadOnlyList<PermissionDependency> Dependencies);
