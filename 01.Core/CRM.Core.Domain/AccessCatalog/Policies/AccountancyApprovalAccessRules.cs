#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;

namespace CRM.Core.Domain.AccessCatalog.Policies;

/// <summary>Approval and rejection share one exact grant per accountancy kind and payment method.</summary>
public static class AccountancyApprovalAccessRules
{
    public sealed record Permission(string Action, AcEnum AccType, PayTypeEnum PayType)
    {
        public bool IsFinancial => PayType is PayTypeEnum.نقدی or PayTypeEnum.چکی;
    }

    public static IReadOnlyList<Permission> Permissions { get; } = Array.AsReadOnly(new[]
    {
        new Permission("ApproveDepositCash", AcEnum.واریزی, PayTypeEnum.نقدی),
        new Permission("ApproveDepositCheque", AcEnum.واریزی, PayTypeEnum.چکی),
        new Permission("ApproveDepositCredit", AcEnum.واریزی, PayTypeEnum.اعتباری),
        new Permission("ApproveDepositBarter", AcEnum.واریزی, PayTypeEnum.تهاتری),
        new Permission("ApproveReturnCash", AcEnum.برگشتی, PayTypeEnum.نقدی),
        new Permission("ApproveReturnCheque", AcEnum.برگشتی, PayTypeEnum.چکی),
        new Permission("ApproveReturnCredit", AcEnum.برگشتی, PayTypeEnum.اعتباری),
        new Permission("ApproveReturnBarter", AcEnum.برگشتی, PayTypeEnum.تهاتری)
    });

    // "Approve" is an operation, never a fallback to the retired Accountancy.Approve grant.
    public static bool IsApprovalAction(string action) =>
        action == "Approve" || Permissions.Any(permission => permission.Action == action);

    public static Expression<Func<Accountancy, bool>> For(IReadOnlyDictionary<string, DealOwnerAccess> grants)
    {
        var row = Expression.Parameter(typeof(Accountancy), "row");
        Expression body = Expression.Constant(false);
        foreach (var permission in Permissions)
        {
            if (!grants.TryGetValue(permission.Action, out var owners) || owners.AllowedOwnerIds is { Length: 0 })
                continue;
            var ownerFilter = DocumentOwnerAccessRules.For<Accountancy>(owners);
            var ownerBody = new RowParameter(ownerFilter.Parameters[0], row).Visit(ownerFilter.Body)!;
            var kind = Expression.Equal(Expression.Property(row, nameof(Accountancy.AccType)), Expression.Constant(permission.AccType));
            var method = Expression.Equal(Expression.Property(row, nameof(Accountancy.PayType)), Expression.Constant(permission.PayType));
            body = Expression.OrElse(body, Expression.AndAlso(Expression.AndAlso(kind, method), ownerBody));
        }
        return Expression.Lambda<Func<Accountancy, bool>>(body, row);
    }

    private sealed class RowParameter(ParameterExpression original, ParameterExpression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == original ? replacement : node;
    }
}
