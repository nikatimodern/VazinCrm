#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>Scoped to one operation/request. Background callers supply the recipient's user ID explicitly.</summary>
public sealed class SalesDocumentAccess(IAccessScopeService scopes, UserContextDb users) : ISalesDocumentAccess
{
    private readonly Dictionary<(string UserId, string Action), RecordAccessRule<PreFactor>> preFactorRules = [];
    private readonly Dictionary<(string UserId, string Action), RecordAccessRule<Factor>> factorRules = [];
    private readonly Dictionary<string, Guid?> externalPeople = new(StringComparer.Ordinal);

    public async Task<Expression<Func<PreFactor, bool>>> PreFactorFilterAsync(string userId, string action, CancellationToken ct) =>
        (await PreFactorRuleAsync(userId, action, ct)).Filter;

    public async Task<Expression<Func<Factor, bool>>> FactorFilterAsync(string userId, string action, CancellationToken ct) =>
        (await FactorRuleAsync(userId, action, ct)).Filter;

    public async Task<bool> AllowsPreFactorAsync(string userId, PreFactor row, string action, CancellationToken ct) =>
        (await PreFactorRuleAsync(userId, action, ct)).Allows(row);

    public async Task<bool> AllowsFactorAsync(string userId, Factor row, string action, CancellationToken ct) =>
        (await FactorRuleAsync(userId, action, ct)).Allows(row);

    private async Task<RecordAccessRule<PreFactor>> PreFactorRuleAsync(string userId, string action, CancellationToken ct)
    {
        var key = (userId, action);
        if (preFactorRules.TryGetValue(key, out var cached)) return cached;
        Expression<Func<PreFactor, bool>> filter;
        if (action == "View" && await ExternalPersonAsync(userId, ct) is Guid person)
            filter = row => row.CustomerId == person;
        else
            filter = SalesDocumentAccessRules.PreFactor(
                await scopes.GetDocumentOwnerAccessAsync(userId, "PreFactor." + action, ct), action);
        if (action != "View")
            filter = Intersect((await PreFactorRuleAsync(userId, "View", ct)).Filter, filter);
        var rule = new RecordAccessRule<PreFactor>(filter);
        preFactorRules.Add(key, rule);
        return rule;
    }

    private async Task<RecordAccessRule<Factor>> FactorRuleAsync(string userId, string action, CancellationToken ct)
    {
        var key = (userId, action);
        if (factorRules.TryGetValue(key, out var cached)) return cached;
        Expression<Func<Factor, bool>> filter;
        if (action == "View" && await ExternalPersonAsync(userId, ct) is Guid person)
            filter = row => row.CustomerId == person;
        else
            filter = SalesDocumentAccessRules.Factor(
                await scopes.GetDocumentOwnerAccessAsync(userId, "Factor." + action, ct), action);
        if (action != "View")
            filter = Intersect((await FactorRuleAsync(userId, "View", ct)).Filter, filter);
        var rule = new RecordAccessRule<Factor>(filter);
        factorRules.Add(key, rule);
        return rule;
    }

    private async Task<Guid?> ExternalPersonAsync(string userId, CancellationToken ct)
    {
        if (externalPeople.TryGetValue(userId, out var cached)) return cached;
        var person = await users.Users.AsNoTracking()
            .Where(user => user.Id == userId && !user.IsEmployee && user.IsCustomer)
            .Select(user => user.PersonId).FirstOrDefaultAsync(ct);
        externalPeople.Add(userId, person);
        return person;
    }

    // Use one expression for SQL filtering and in-memory capabilities, including View for mutations.
    private static Expression<Func<T, bool>> Intersect<T>(Expression<Func<T, bool>> view, Expression<Func<T, bool>> action)
    {
        var body = new ParameterReplacement(action.Parameters[0], view.Parameters[0]).Visit(action.Body)!;
        return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(view.Body, body), view.Parameters);
    }

    private sealed class ParameterReplacement(ParameterExpression source, ParameterExpression target) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == source ? target : node;
    }

}
