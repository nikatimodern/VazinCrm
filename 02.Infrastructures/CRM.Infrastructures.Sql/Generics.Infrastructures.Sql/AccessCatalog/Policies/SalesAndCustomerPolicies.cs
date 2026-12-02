#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal sealed class CustomerEntityPolicy(AccessPolicyContext context) : EntityAccessPolicy<Customer>(context)
{
    public override async Task<bool> HasCapabilityAsync(string action, CancellationToken ct) =>
        await base.HasCapabilityAsync(action, ct) || (action == "View" && await Context.ExternalPersonAsync(ct) != null);
    protected override bool QueryMaterializedRows => true;
    protected override IQueryable<Customer> Records => Context.Database.Customers.IgnoreQueryFilters().AsNoTracking();
    public override Task<DealOwnerAccess> OwnersAsync(string action, CancellationToken ct) =>
        Context.OwnersAsync(Key(action), async () =>
        {
            var owners = await Context.CustomerOwnersAsync(Key(action), ct);
            return new(owners.AllowedOwnerIds?.Select(id => id.ToString()).ToArray(),
                owners.ExcludedOwnerIds.Select(id => id.ToString()).ToArray());
        });
    protected override async Task<IQueryable<Customer>> ApplyActionAsync(IQueryable<Customer> query, string action, CancellationToken ct)
    {
        var owners = await Context.CustomerOwnersAsync(Key(action), ct);
        if (owners.AllowedOwnerIds is { Length: 0 }) return query.Where(row => false);
        if (owners.AllowedOwnerIds is { } allowed)
            query = query.Where(row => Context.Database.UserCustomers.Any(link => link.CustomerId == row.Id && allowed.Contains(link.UserId)));
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            query = query.Where(row => !Context.Database.UserCustomers.Any(link => link.CustomerId == row.Id && excluded.Contains(link.UserId)));
        }
        return query;
    }
}

internal sealed class DealEntityPolicy(AccessPolicyContext context) : EntityAccessPolicy<Deal>(context)
{
    protected override bool QueryMaterializedRows => true;
    public override bool RequiresView(string action) => action is not ("View" or "ViewOverdue");
    public override Task<DealOwnerAccess> OwnersAsync(string action, CancellationToken ct) =>
        Context.OwnersAsync(Key(action), () => Context.Scopes.GetDealOwnerAccessAsync(Context.UserId, Key(action), ct));
    protected override async Task<IQueryable<Deal>> ApplyActionAsync(IQueryable<Deal> query, string action, CancellationToken ct)
    {
        var owners = await OwnersAsync(action, ct);
        if (owners.AllowedOwnerIds is { } allowed) query = query.Where(row => allowed.Contains(row.UserCreatorID));
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            query = query.Where(row => !excluded.Contains(row.UserCreatorID));
        }
        return query;
    }
}

internal sealed class PreFactorEntityPolicy(AccessPolicyContext context, ISalesDocumentAccess sales)
    : EntityAccessPolicy<PreFactor>(context)
{
    public async Task<bool> CanChangeExpertAsync(Guid id, string action, CancellationToken ct)
    {
        if (action is not ("ChangeSalesExpert" or "ChangeSupplyExpert")) return false;
        if (!await CanAsync(action, id, ct)) return false;
        return await Context.Database.PreFactors.AsNoTracking().AnyAsync(row => row.Id == id &&
            (row.Deal == null || row.Deal.FinancialStatus != CRM.Core.Domain.Deals.Enums.DealFinancialStausEnum.تایید_شده), ct);
    }
    public override async Task<IQueryable<PreFactor>> ApplyAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) =>
        query.Where(await sales.PreFactorFilterAsync(Context.UserId, action, ct));
    public override Task<bool> AllowsAsync(PreFactor row, string action, CancellationToken ct) =>
        sales.AllowsPreFactorAsync(Context.UserId, row, action, ct);
    public override async Task<bool> HasViewAsync(CancellationToken ct) =>
        await base.HasViewAsync(ct) || await Context.ExternalPersonAsync(ct) != null;
}

internal sealed class FactorEntityPolicy(AccessPolicyContext context, ISalesDocumentAccess sales)
    : EntityAccessPolicy<Factor>(context)
{
    public override bool RequiresView(string action) => action is not ("View" or "ViewExternal");
    public override async Task<IQueryable<Factor>> ApplyAsync(IQueryable<Factor> query, string action, CancellationToken ct) =>
        query.Where(await sales.FactorFilterAsync(Context.UserId, action, ct));
    public override Task<bool> AllowsAsync(Factor row, string action, CancellationToken ct) =>
        sales.AllowsFactorAsync(Context.UserId, row, action, ct);
    public override async Task<bool> HasViewAsync(CancellationToken ct) =>
        await base.HasViewAsync(ct) || await Context.ExternalPersonAsync(ct) != null;
}
