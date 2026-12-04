#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Entities;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public enum PermissionConditionMode { InheritDefault, Custom, None }

public sealed record PermissionConditionGroup(PermissionConditionTarget Target, IReadOnlyList<PermissionCondition> Conditions);

public sealed record PermissionAssignmentConditions(PermissionConditionMode Mode, IReadOnlyList<PermissionConditionGroup>? Groups = null);

public sealed record PermissionAssignment(byte Scope, PermissionConditionMode Mode,
    IReadOnlyList<PermissionConditionGroup>? Groups = null);

public sealed record PersonalPermissionAssignment(bool IsAllowed, PermissionAssignment Assignment);

/// <summary>Preserves the grant boundary when composing SQL and materialized record decisions.</summary>
public static class PermissionAssignmentRules
{
    public static IEnumerable<PermissionAssignment> Resolve(string entity, bool supportsScope,
        IEnumerable<PermissionAssignment> roles, PersonalPermissionAssignment? personal)
    {
        if (personal != null)
        {
            if (AccessGrantRules.Resolve(entity, supportsScope, [], personal.IsAllowed, personal.Assignment.Scope) != AccessScopes.None)
                yield return personal.Assignment;
            yield break;
        }

        foreach (var role in roles)
            if (AccessGrantRules.IsValidRoleScope(supportsScope, role.Scope))
                yield return role;
    }

    public static RecordAccessRule<T> Compose<T>(IEnumerable<PermissionAssignment> assignments,
        IReadOnlyList<PermissionConditionGroup> defaults, Func<PermissionAssignment, Expression<Func<T, bool>>?> bindScope,
        Func<PermissionConditionTarget, PermissionCondition, Expression<Func<T, bool>>?> bindCondition)
    {
        var row = Expression.Parameter(typeof(T), "row");
        Expression union = Expression.Constant(false);
        foreach (var assignment in assignments)
        {
            if (!AccessScopes.IsOverrideGrant(assignment.Scope) || !TryResolveGroups(assignment, defaults, out var groups)) continue;
            var scope = bindScope(assignment);
            if (scope == null) continue;

            var subject = BuildGroupFilter(row, groups, PermissionConditionTarget.Subject, bindCondition);
            var record = BuildGroupFilter(row, groups, PermissionConditionTarget.Record, bindCondition);
            if (subject == null || record == null) continue;

            union = Expression.OrElse(union, Expression.AndAlso(OnRow(scope, row), Expression.AndAlso(subject, record)));
        }
        return new(Expression.Lambda<Func<T, bool>>(union, row));
    }

    public static bool TryResolveGroups(PermissionAssignment assignment, IReadOnlyList<PermissionConditionGroup> defaults,
        out IReadOnlyList<PermissionConditionGroup> groups)
    {
        groups = [];
        switch (assignment.Mode)
        {
            case PermissionConditionMode.InheritDefault when assignment.Groups is null or { Count: 0 }:
                groups = defaults;
                break;
            case PermissionConditionMode.Custom when assignment.Groups is { Count: > 0 } custom:
                groups = custom;
                break;
            case PermissionConditionMode.None when assignment.Groups is null or { Count: 0 }:
                break;
            default:
                return false;
        }
        return groups.All(group => group != null && Enum.IsDefined(group.Target) &&
            group.Conditions is { Count: > 0 } && group.Conditions.All(condition =>
                condition != null && !string.IsNullOrWhiteSpace(condition.Type) && condition.Value != null &&
                Enum.IsDefined(condition.Operator)));
    }

    private static Expression? BuildGroupFilter<T>(ParameterExpression row, IReadOnlyList<PermissionConditionGroup> groups,
        PermissionConditionTarget target, Func<PermissionConditionTarget, PermissionCondition, Expression<Func<T, bool>>?> bind)
    {
        Expression? alternatives = null;
        foreach (var group in groups.Where(group => group.Target == target))
        {
            Expression required = Expression.Constant(true);
            foreach (var condition in group.Conditions)
            {
                var test = bind(target, condition);
                if (test == null) return null;
                required = Expression.AndAlso(required, OnRow(test, row));
            }
            alternatives = alternatives == null ? required : Expression.OrElse(alternatives, required);
        }
        return alternatives ?? Expression.Constant(true);
    }

    private static Expression OnRow<T>(Expression<Func<T, bool>> predicate, ParameterExpression row) =>
        new ReplaceParameter(predicate.Parameters[0], row).Visit(predicate.Body)!;

    private sealed class ReplaceParameter(ParameterExpression original, ParameterExpression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == original ? replacement : node;
    }
}
