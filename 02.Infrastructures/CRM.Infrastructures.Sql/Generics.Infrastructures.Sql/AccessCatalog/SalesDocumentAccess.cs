#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>Scoped to one operation/request. Background callers supply the recipient's user ID explicitly.</summary>
public sealed class SalesDocumentAccess(IAccessScopeService scopes) : ISalesDocumentAccess
{
    private readonly Dictionary<(string UserId, string Action), RecordAccessRule<PreFactor>> preFactorRules = [];
    private readonly Dictionary<(string UserId, string Action), RecordAccessRule<Factor>> factorRules = [];

    public async Task<Expression<Func<PreFactor, bool>>> PreFactorFilterAsync(string userId, string action, CancellationToken ct, bool includeView = true) =>
        includeView ? (await PreFactorRuleAsync(userId, action, ct)).Filter :
            await PreFactorScopeFilterAsync(userId, action, ct);

    public async Task<Expression<Func<Factor, bool>>> FactorFilterAsync(string userId, string action, CancellationToken ct, bool includeView = true) =>
        includeView ? (await FactorRuleAsync(userId, action, ct)).Filter :
            await ScopeFilterAsync(userId, "Factor", action, SalesDocumentAccessRules.Factor, (Factor row) => row.CustomerId, ct);

    public async Task<bool> AllowsPreFactorAsync(string userId, PreFactor row, string action, CancellationToken ct) =>
        (await PreFactorRuleAsync(userId, action, ct)).Allows(row);

    public async Task<bool> AllowsFactorAsync(string userId, Factor row, string action, CancellationToken ct) =>
        (await FactorRuleAsync(userId, action, ct)).Allows(row);

    private async Task<RecordAccessRule<PreFactor>> PreFactorRuleAsync(string userId, string action, CancellationToken ct)
    {
        var key = (userId, action);
        if (preFactorRules.TryGetValue(key, out var cached)) return cached;
        var filter = await PreFactorScopeFilterAsync(userId, action, ct);
        if (action != "View")
            filter = Intersect((await PreFactorRuleAsync(userId, "View", ct)).Filter, filter);
        var rule = new RecordAccessRule<PreFactor>(filter);
        preFactorRules.Add(key, rule);
        return rule;
    }

    private async Task<Expression<Func<PreFactor, bool>>> PreFactorScopeFilterAsync(string userId, string action, CancellationToken ct)
    {
        // Temporary stage exception. The verified role never grants View, Edit, Delete or a wider owner scope.
        var bypassDraftStage = action is ("Edit" or "Delete") &&
            (await scopes.GetSnapshotAsync(userId, ct)) is { IsEmployee: true } snapshot &&
            snapshot.Roles.Contains("مدیر ارشد", StringComparer.Ordinal);
        return await ScopeFilterAsync(userId, "PreFactor", action,
            (owners, operation) => SalesDocumentAccessRules.PreFactor(owners, operation, bypassDraftStage),
            (PreFactor row) => row.CustomerId, ct);
    }

    private async Task<RecordAccessRule<Factor>> FactorRuleAsync(string userId, string action, CancellationToken ct)
    {
        var key = (userId, action);
        if (factorRules.TryGetValue(key, out var cached)) return cached;
        var filter = await ScopeFilterAsync(userId, "Factor", action, SalesDocumentAccessRules.Factor,
            (Factor row) => row.CustomerId, ct);
        if (action != "View")
            filter = Intersect((await FactorRuleAsync(userId, "View", ct)).Filter, filter);
        var rule = new RecordAccessRule<Factor>(filter);
        factorRules.Add(key, rule);
        return rule;
    }

    private async Task<Expression<Func<T, bool>>> ScopeFilterAsync<T>(string userId, string entity, string action,
        Func<DealOwnerAccess, string, Expression<Func<T, bool>>> rule, Expression<Func<T, Guid?>> customer, CancellationToken ct)
    {
        var key = entity + "." + action;
        if (action == "View")
        {
            var snapshot = await scopes.GetSnapshotAsync(userId, ct);
            if (snapshot.IsCustomer && !snapshot.IsEmployee)
            {
                var scope = snapshot.Scope(key);
                if (scope == AccessScopes.None || snapshot.ExternalPersonId is not Guid person) return row => false;
                Expression<Func<Guid?>> customerId = () => person;
                var match = Expression.Lambda<Func<T, bool>>(
                    Expression.Equal(customer.Body, customerId.Body), customer.Parameters);
                if (scope is AccessScopes.Own or AccessScopes.All) return match;
                return Intersect(match, rule(await scopes.GetDocumentOwnerAccessAsync(userId, key, ct), action));
            }
        }
        return rule(await scopes.GetDocumentOwnerAccessAsync(userId, key, ct), action);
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
