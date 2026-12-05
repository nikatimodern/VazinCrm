#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal sealed class CustomerEntityPolicy(AccessPolicyContext context) : EntityAccessPolicy<Customer>(context)
{
    protected override bool QueryMaterializedRows => true;
    internal override async Task<bool> AllowsProposedScopeAsync(Customer row, string action, CancellationToken ct)
    {
        if (!Guid.TryParse(Context.UserId, out var owner) || !string.Equals(row.UserCreatorID, Context.UserId, StringComparison.Ordinal))
            return false;
        var snapshot = await Context.Scopes.GetSnapshotAsync(Context.UserId, ct);
        if (snapshot.IsCustomer && !snapshot.IsEmployee) return false;

        // Creation links the new customer to the acting user in the same transaction.
        var owners = await Context.CustomerOwnersAsync(Key(action), ct);
        return (owners.AllowedOwnerIds == null || owners.AllowedOwnerIds.Contains(owner)) &&
            !owners.ExcludedOwnerIds.Contains(owner);
    }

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
        if (action == "View")
        {
            var snapshot = await Context.Scopes.GetSnapshotAsync(Context.UserId, ct);
            if (snapshot.IsCustomer && !snapshot.IsEmployee)
            {
                var scope = snapshot.Scope(Key(action));
                if (scope == AccessScopes.None || snapshot.ExternalPersonId is not Guid person) return query.Where(row => false);
                query = query.Where(row => row.Id == person);
                if (scope is AccessScopes.Own or AccessScopes.All) return query;
            }
        }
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
    public override bool RequiresView(string action) => action is not ("View" or "ViewOverdue" or "ManageFollowUp");

    internal override async Task<bool> AllowsProposedScopeAsync(Deal row, string action, CancellationToken ct) =>
        (await OwnersAsync(action, ct)).Allows(row.UserCreatorID) &&
        (row.CustomerId is not Guid customer || await Registry.CanAsync("Customer", "View", customer, ct));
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
    protected override async Task<IQueryable<PreFactor>> ApplyGrantAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) =>
        query.Where(await sales.PreFactorFilterAsync(Context.UserId, action, ct));
    protected override async Task<IQueryable<PreFactor>> ApplyActionAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) =>
        query.Where(await sales.PreFactorFilterAsync(Context.UserId, action, ct, includeView: false));

    protected override Task<bool> AllowsGrantAsync(PreFactor row, string action, CancellationToken ct) =>
        sales.AllowsPreFactorAsync(Context.UserId, row, action, ct);
}

internal sealed class FactorEntityPolicy(AccessPolicyContext context, ISalesDocumentAccess sales)
    : EntityAccessPolicy<Factor>(context)
{
    public override bool RequiresView(string action) => action is not ("View" or "ViewExternal");
    internal override bool RequiresRecordView(string action) => action != "View";
    protected override async Task<IQueryable<Factor>> ApplyGrantAsync(IQueryable<Factor> query, string action, CancellationToken ct) =>
        query.Where(await sales.FactorFilterAsync(Context.UserId, action, ct));
    protected override async Task<IQueryable<Factor>> ApplyActionAsync(IQueryable<Factor> query, string action, CancellationToken ct) =>
        query.Where(await sales.FactorFilterAsync(Context.UserId, action, ct, includeView: false));
    protected override Task<bool> AllowsGrantAsync(Factor row, string action, CancellationToken ct) =>
        sales.AllowsFactorAsync(Context.UserId, row, action, ct);
}
