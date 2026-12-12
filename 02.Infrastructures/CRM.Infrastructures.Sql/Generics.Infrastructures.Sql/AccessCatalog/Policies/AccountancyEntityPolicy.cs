#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Deals.Enums;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal sealed class AccountancyEntityPolicy(AccessPolicyContext context) : EntityAccessPolicy<Accountancy>(context)
{
    // General View remains an explicit grant for all methods; exact views are independent.
    public override bool RequiresView(string action) =>
        !AccountancyViewAccessRules.IsExactView(action) && base.RequiresView(action);

    public override Task<bool> HasViewAsync(CancellationToken ct) => Registry.HasViewAsync(Entity, ct);

    protected override Task<bool> NeedsRecordQueryAsync(string action, CancellationToken ct) => Task.FromResult(true);

    public override async Task<IQueryable<Accountancy>> ApplyAsync(IQueryable<Accountancy> query, string action, CancellationToken ct)
    {
        if (action != "View") return await base.ApplyAsync(query, action, ct);
        var visible = (await base.ApplyAsync(query, action, ct)).Select(row => row.Id);
        foreach (var permission in AccountancyViewAccessRules.Permissions)
        {
            if (!await Registry.HasAnyAsync(Entity, permission.Action, ct)) continue;
            var exact = await base.ApplyAsync(query, permission.Action, ct);
            visible = visible.Union(exact.Select(row => row.Id));
        }
        return query.Where(row => visible.Contains(row.Id));
    }

    protected override async Task<IQueryable<Accountancy>> ApplyGrantAsync(IQueryable<Accountancy> query, string action, CancellationToken ct)
    {
        if (action == "View" || AccountancyViewAccessRules.IsExactView(action))
            return await base.ApplyGrantAsync(query, action, ct);
        query = await ApplyAsync(query, "View", ct);
        if (action != "Approve") return await ScopeQueryAsync(query, action, ct, includeView: false);

        IQueryable<System.Guid>? permitted = null;
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
        {
            if (!await Registry.HasCapabilityAsync(Entity, permission.Action, ct)) continue;
            var exact = await Registry.ApplyAsync(query, permission.Action, ct);
            var ids = exact.Select(row => row.Id);
            permitted = permitted == null ? ids : permitted.Union(ids);
        }

        return permitted == null ? query.Where(row => false) : query.Where(row => permitted.Contains(row.Id));
    }

    // Statement View and submission use the creator of the statement or its actual parent.
    // Other mutation scopes retain their existing, independent ownership rules.
    protected override async Task<IQueryable<Accountancy>> ApplyActionAsync(
        IQueryable<Accountancy> query, string action, CancellationToken ct)
    {
        if (action != "View" && action != "SendToFinancial" && !AccountancyViewAccessRules.IsExactView(action))
            return await base.ApplyActionAsync(query, action, ct);

        var owners = await OwnersAsync(action, ct);
        var preFactors = Context.Database.PreFactors;
        var deals = Context.Database.Deals;
        if (owners.AllowedOwnerIds is { } allowedOwners)
        {
            var allowed = allowedOwners.Select(id => id.ToUpperInvariant()).ToArray();
            query = query.Where(row => allowed.Contains((row.UserCreatorID ?? "").ToUpper()) ||
                preFactors.Any(parent => parent.Id == row.pfid &&
                    allowed.Contains((parent.UserCreatorID ?? "").ToUpper())) ||
                deals.Any(parent => (parent.Id == row.DealId ||
                    preFactors.Any(pf => pf.Id == row.pfid && pf.DealId == parent.Id)) &&
                    allowed.Contains((parent.UserCreatorID ?? "").ToUpper())));
        }
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
            query = query.Where(row => !excluded.Contains((row.UserCreatorID ?? "").ToUpper()) &&
                !preFactors.Any(parent => parent.Id == row.pfid &&
                    excluded.Contains((parent.UserCreatorID ?? "").ToUpper())) &&
                !deals.Any(parent => (parent.Id == row.DealId ||
                    preFactors.Any(pf => pf.Id == row.pfid && pf.DealId == parent.Id)) &&
                    excluded.Contains((parent.UserCreatorID ?? "").ToUpper())));
        }

        if (AccountancyViewAccessRules.IsExactView(action))
        {
            var method = AccountancyViewAccessRules.Permissions.Single(permission => permission.Action == action).PayType;
            query = query.Where(row => row.PayType == method);
        }
        if (action == "SendToFinancial")
            query = query.Where(row => row.InvoiceType != InvoiceTypeEnum.تنخواه &&
                (row.Status == AccStatusEnum.ثبت_اولیه || row.Status == AccStatusEnum.رد_شده) &&
                !deals.Any(deal => deal.Id == row.DealId &&
                    deal.FinancialStatus == DealFinancialStausEnum.تایید_شده));
        return query;
    }

    protected override async Task<Expression<System.Func<Accountancy, bool>>> FilterAsync(string action, CancellationToken ct)
    {
        if (AccountancyViewAccessRules.IsExactView(action))
            return AccountancyViewAccessRules.For(await OwnersAsync(action, ct), action);
        if (!AccountancyApprovalAccessRules.IsApprovalAction(action))
            return AccountancyAccessRules.For(await OwnersAsync(action, ct), action);
        var grants = new Dictionary<string, DealOwnerAccess>();
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if (action == permission.Action)
                grants.Add(permission.Action, await OwnersAsync(permission.Action, ct));
        return AccountancyApprovalAccessRules.For(grants);
    }
    public override async Task<bool> HasAsync(string action, CancellationToken ct)
    {
        if (action != "Approve") return await base.HasAsync(action, ct);
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if (!await Registry.HasAsync(Entity, permission.Action, ct)) return false;
        return true;
    }
    public override Task<bool> HasAnyAsync(string action, CancellationToken ct) =>
        action == "Approve" ? HasApprovalAsync(null, ct) : base.HasAnyAsync(action, ct);
    public async Task<bool> HasApprovalAsync(bool? financial, CancellationToken ct)
    {
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if ((!financial.HasValue || permission.IsFinancial == financial.Value) &&
                await Registry.HasCapabilityAsync(Entity, permission.Action, ct)) return true;
        return false;
    }
}
