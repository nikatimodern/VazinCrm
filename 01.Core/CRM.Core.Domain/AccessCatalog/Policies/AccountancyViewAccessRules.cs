#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AccessCatalog.Repositories;

namespace CRM.Core.Domain.AccessCatalog.Policies;

/// <summary>Exact payment-method View grants; no optional condition is required.</summary>
public static class AccountancyViewAccessRules
{
    public sealed record Permission(string Action, PayTypeEnum PayType);
    public static IReadOnlyList<Permission> Permissions { get; } = Array.AsReadOnly(new[]
    {
        new Permission("ViewCash", PayTypeEnum.نقدی),
        new Permission("ViewCheque", PayTypeEnum.چکی),
        new Permission("ViewCredit", PayTypeEnum.اعتباری),
        new Permission("ViewBarter", PayTypeEnum.تهاتری)
    });
    public static bool IsExactView(string action) => Permissions.Any(p => p.Action == action);
    public static Expression<Func<Accountancy, bool>> For(DealOwnerAccess owners, string action)
    {
        var permission = Permissions.SingleOrDefault(p => p.Action == action);
        if (permission == null) return row => false;
        var filter = DocumentOwnerAccessRules.For<Accountancy>(owners);
        var method = permission.PayType;
        Expression<Func<Accountancy, bool>> type = row => row.PayType == method;
        var body = new ReplaceParameter(type.Parameters[0], filter.Parameters[0]).Visit(type.Body)!;
        return Expression.Lambda<Func<Accountancy, bool>>(Expression.AndAlso(filter.Body, body), filter.Parameters);
    }
    private sealed class ReplaceParameter(ParameterExpression original, ParameterExpression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == original ? replacement : node;
    }
}
