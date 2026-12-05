#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Contacts.Entities;
using CRM.Core.Domain.Contacts.Enum;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Reports.Entities;
using CRM.Core.Domain.Carizos.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.CallRecordings.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Framework.Domain;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal abstract class RelatedEntityPolicy<T>(AccessPolicyContext context) : EntityAccessPolicy<T>(context) where T : BaseEntity
{
    protected override bool QueryMaterializedRows => true;
}

internal sealed class AgentEntityPolicy(AccessPolicyContext context, EntityPolicyRegistry policies) : RelatedEntityPolicy<Agent>(context)
{
    public override IReadOnlyList<PermissionKey> RelatedViews { get; } = [new("Customer", "View")];
    protected override async Task<IQueryable<Agent>> ApplyActionAsync(IQueryable<Agent> query, string action, CancellationToken ct)
    {
        var customers = await policies.ApplyAsync(Context.Database.Customers.AsNoTracking().Where(row => !row.IsDeleted), "View", ct);
        query = query.Where(row => !row.IsDeleted && row.CustomerId.HasValue && customers.Any(parent => parent.Id == row.CustomerId.Value));
        return await base.ApplyActionAsync(query, action, ct);
    }
}

internal sealed class ContactEntityPolicy(AccessPolicyContext context, EntityPolicyRegistry policies) : RelatedEntityPolicy<Contact>(context)
{
    public override IReadOnlyList<PermissionKey> RelatedViews { get; } = [new("Customer", "View"), new("Agent", "View")];
    protected override async Task<IQueryable<Contact>> ApplyActionAsync(IQueryable<Contact> query, string action, CancellationToken ct)
    {
        var customers = await policies.ApplyAsync(Context.Database.Customers.AsNoTracking().Where(row => !row.IsDeleted), "View", ct);
        var agents = await policies.ApplyAsync(Context.Database.Agents.AsNoTracking(), "View", ct);
        query = query.Where(row => !row.IsDeleted && row.EntityId.HasValue &&
            ((row.ContactType == ContactTypeEnum.Customer && customers.Any(parent => parent.Id == row.EntityId.Value)) ||
             (row.ContactType == ContactTypeEnum.Agent && agents.Any(parent => !parent.IsDeleted && parent.Id == row.EntityId.Value &&
                 parent.CustomerId.HasValue && customers.Any(customer => customer.Id == parent.CustomerId.Value)))));
        return await base.ApplyActionAsync(query, action, ct);
    }
}

internal sealed class ReportEntityPolicy(AccessPolicyContext context, EntityPolicyRegistry policies) : RelatedEntityPolicy<Report>(context)
{
    public override IReadOnlyList<PermissionKey> RelatedViews { get; } = [new("Customer", "View"), new("Deal", "View"), new("CallRecording", "View")];
    protected override async Task<IQueryable<Report>> ApplyActionAsync(IQueryable<Report> query, string action, CancellationToken ct)
    {
        var customers = await policies.ApplyAsync(Context.Database.Customers.AsNoTracking(), "View", ct);
        var deals = await policies.ApplyAsync(Context.Database.Deals.AsNoTracking(), "View", ct);
        var calls = await policies.ApplyAsync(Context.Database.CallRecordings.AsNoTracking(), "View", ct);
        query = query.Where(row => (!row.CustomerId.HasValue || customers.Any(parent => parent.Id == row.CustomerId.Value)) &&
            (!row.DealId.HasValue || deals.Any(parent => parent.Id == row.DealId.Value)) &&
            (!row.CallRecordingId.HasValue || calls.Any(parent => parent.Id == row.CallRecordingId.Value)));
        return await base.ApplyActionAsync(query, action, ct);
    }
}

internal sealed class CarizoEntityPolicy(AccessPolicyContext context, EntityPolicyRegistry policies) : RelatedEntityPolicy<Carizo>(context)
{
    public override IReadOnlyList<PermissionKey> RelatedViews { get; } =
        [new("Deal", "View"), new("Report", "View"), new("Accountancy", "View"), new("Customer", "View"), new("PreFactor", "View")];

    internal override async Task<bool> AllowsProposedScopeAsync(Carizo row, string action, CancellationToken ct)
    {
        if (row.EntityId is Guid id &&
            (row.EntityType is not ("Deal" or "Report") || !await policies.CanAsync(row.EntityType, "View", id, ct)))
            return false;
        return CarizoAccessRules.For(action, await OwnersAsync(action, ct), await OwnersAsync("Assign", ct)).Compile()(row);
    }

    protected override async Task<IQueryable<Carizo>> ApplyActionAsync(IQueryable<Carizo> query, string action, CancellationToken ct)
    {
        var owners = await OwnersAsync(action, ct);
        if (owners.AllowedOwnerIds is { Length: 0 }) return query.Where(row => false);
        var deals = await policies.ApplyAsync(Context.Database.Deals.AsNoTracking(), "View", ct);
        var reports = await policies.ApplyAsync(Context.Database.Reports.AsNoTracking(), "View", ct);
        var deposits = await policies.ApplyAsync(Context.Database.Accountancies.AsNoTracking(), "View", ct);
        var customers = await policies.ApplyAsync(Context.Database.Customers.AsNoTracking(), "View", ct);
        var preFactors = await policies.ApplyAsync(Context.Database.PreFactors.AsNoTracking(), "View", ct);
        var visiblePreFactors = preFactors.Where(pf => !pf.CustomerId.HasValue || customers.Any(customer => customer.Id == pf.CustomerId.Value));
        query = query.Where(row => !row.EntityId.HasValue ||
            (row.EntityType == "Deal" && deals.Any(parent => parent.Id == row.EntityId.Value)) ||
            (row.EntityType == "Report" && reports.Any(parent => parent.Id == row.EntityId.Value)) ||
            (row.EntityType == "Acc" && deposits.Any(parent => parent.Id == row.EntityId.Value &&
                (!row.Systematic || !parent.pfid.HasValue || visiblePreFactors.Any(pf => pf.Id == parent.pfid.Value)))));
        return query.Where(CarizoAccessRules.For(action, owners, await OwnersAsync("Assign", ct)));
    }
}

internal sealed class SupplyEntityPolicy(AccessPolicyContext context) : RelatedEntityPolicy<Supply>(context)
{
    protected override async Task<IQueryable<Supply>> ApplyActionAsync(IQueryable<Supply> query, string action, CancellationToken ct)
    {
        var owners = await OwnersAsync(action, ct);
        if (owners.AllowedOwnerIds is { } allowed)
        {
            var ids = allowed.Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse).ToArray();
            query = query.Where(row => allowed.Contains(row.UserCreatorID) || Context.Database.PreFactors.Any(parent =>
                parent.Id == row.PfId && parent.UserTaminId.HasValue && ids.Contains(parent.UserTaminId.Value)));
        }
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            var ids = excluded.Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse).ToArray();
            query = query.Where(row => !excluded.Contains(row.UserCreatorID) && !Context.Database.PreFactors.Any(parent =>
                parent.Id == row.PfId && parent.UserTaminId.HasValue && ids.Contains(parent.UserTaminId.Value)));
        }
        return query;
    }
}
