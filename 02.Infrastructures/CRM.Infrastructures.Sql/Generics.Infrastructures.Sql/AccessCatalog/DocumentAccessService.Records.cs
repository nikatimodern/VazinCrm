#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Orders.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.Checks.Entities;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Transfers.Entities;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Core.Domain.Contracts.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Contacts.Entities;
using CRM.Core.Domain.Contacts.Enum;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Carizos.Entities;
using CRM.Core.Domain.Reports.Entities;
using CRM.Core.Domain.CallRecordings.Entities;
using CRM.Framework.Domain;
using CRM.Infrastructures.Sql;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public async Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity
    {
        if (typeof(T) == typeof(PreFactor))
            return (IQueryable<T>)(object)await PreFactorsAsync((IQueryable<PreFactor>)(object)query, action, ct);
        if (typeof(T) == typeof(Factor))
            return (IQueryable<T>)(object)await FactorsAsync((IQueryable<Factor>)(object)query, action, ct);
        if (typeof(T) == typeof(Customer))
            return (IQueryable<T>)(object)await CustomersAsync((IQueryable<Customer>)(object)query, action, ct);
        if (typeof(T) == typeof(Deal))
            return (IQueryable<T>)(object)await DealsAsync((IQueryable<Deal>)(object)query, action, ct);
        if (action != "View") query = await ApplyActionAsync(query, "View", ct);
        return await ApplyActionAsync(query, action, ct);
    }

    private async Task<IQueryable<T>> ApplyActionAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity
    {
        var entity = typeof(T).Name;
        if (WarehouseEnforced && IsWarehouseEntity(entity))
            return await WarehouseScopeAsync(query, entity, action, ct);

        var owners = await OwnersAsync(entity + "." + action, ct);
        if (owners.AllowedOwnerIds is { Length: 0 }) return query.Where(x => false);
        var allowed = owners.AllowedOwnerIds;
        var excluded = owners.ExcludedOwnerIds;
        if (typeof(T) == typeof(Agent))
        {
            var agents = (IQueryable<Agent>)(object)query;
            var customers = await CustomersAsync(db.Customers.AsNoTracking().Where(c => !c.IsDeleted), "View", ct);
            agents = agents.Where(a => !a.IsDeleted && a.CustomerId.HasValue &&
                customers.Any(c => c.Id == a.CustomerId.Value));
            query = (IQueryable<T>)(object)agents;
        }
        if (typeof(T) == typeof(Contact))
        {
            var contacts = (IQueryable<Contact>)(object)query;
            var customers = await CustomersAsync(db.Customers.AsNoTracking().Where(c => !c.IsDeleted), "View", ct);
            var agents = await ApplyAsync(db.Agents.AsNoTracking(), "View", ct);
            // EntityId is the polymorphic parent. Require the owning customer even for an agent contact.
            contacts = contacts.Where(c => !c.IsDeleted && c.EntityId.HasValue &&
                ((c.ContactType == ContactTypeEnum.Customer && customers.Any(p => p.Id == c.EntityId.Value)) ||
                 (c.ContactType == ContactTypeEnum.Agent && agents.Any(a => !a.IsDeleted && a.Id == c.EntityId.Value &&
                     a.CustomerId.HasValue && customers.Any(p => p.Id == a.CustomerId.Value)))));
            query = (IQueryable<T>)(object)contacts;
        }
        if (typeof(T) == typeof(Report))
        {
            var rows = (IQueryable<Report>)(object)query;
            var customers = await CustomersAsync(db.Customers.AsNoTracking(), "View", ct);
            var deals = await DealsAsync(db.Deals.AsNoTracking(), "View", ct);
            rows = rows.Where(r => (!r.CustomerId.HasValue || customers.Any(c => c.Id == r.CustomerId.Value))
                && (!r.DealId.HasValue || deals.Any(d => d.Id == r.DealId.Value)));
            if (IsEnforced("CallRecording"))
            {
                var calls = await ApplyAsync(db.CallRecordings.AsNoTracking(), "View", ct);
                rows = rows.Where(r => !r.CallRecordingId.HasValue || calls.Any(c => c.Id == r.CallRecordingId.Value));
            }
            query = (IQueryable<T>)(object)rows;
        }
        if (typeof(T) == typeof(Carizo))
        {
            var rows = (IQueryable<Carizo>)(object)query;
            var deals = await DealsAsync(db.Deals.AsNoTracking(), "View", ct);
            var reports = await ApplyAsync(db.Reports.AsNoTracking(), "View", ct);
            var deposits = await ApplyAsync(db.Accountancies.AsNoTracking(), "View", ct);
            rows = rows.Where(t => !t.EntityId.HasValue ||
                (t.EntityType == "Deal" && deals.Any(d => d.Id == t.EntityId.Value)) ||
                (t.EntityType == "Report" && reports.Any(r => r.Id == t.EntityId.Value)) ||
                (t.EntityType == "Acc" && deposits.Any(a => a.Id == t.EntityId.Value)));
            if (action == "Assign")
                return (IQueryable<T>)(object)rows.Where((await OwnerRuleAsync<Carizo>(action, ct)).Filter);
            var managesCreated = action is "View" or "Edit" or "Delete";
            var assignments = await OwnersAsync("Carizo.Assign", ct);
            var assignable = db.Carizos.AsNoTracking().Where(DocumentOwnerAccessRules.For<Carizo>(assignments));
            if (allowed != null) rows = rows.Where(row => allowed.Contains(row.AssignUserId) ||
                (managesCreated && allowed.Contains(row.UserCreatorID) && assignable.Any(task => task.Id == row.Id)));
            if (excluded.Length > 0) rows = rows.Where(row => !excluded.Contains(row.AssignUserId) &&
                (!managesCreated || !excluded.Contains(row.UserCreatorID)));
            return (IQueryable<T>)(object)rows;
        }
        if (typeof(T) == typeof(Supply))
        {
            var supplies = (IQueryable<Supply>)(object)query;
            if (allowed != null)
            {
                var ids = allowed.Where(s => Guid.TryParse(s, out _)).Select(Guid.Parse).ToArray();
                supplies = supplies.Where(x => allowed.Contains(x.UserCreatorID) || db.PreFactors.Any(p => p.Id == x.PfId && p.UserTaminId.HasValue && ids.Contains(p.UserTaminId.Value)));
            }
            if (excluded.Length > 0)
            {
                var ids = excluded.Where(s => Guid.TryParse(s, out _)).Select(Guid.Parse).ToArray();
                supplies = supplies.Where(x => !excluded.Contains(x.UserCreatorID) && !db.PreFactors.Any(p => p.Id == x.PfId && p.UserTaminId.HasValue && ids.Contains(p.UserTaminId.Value)));
            }
            return (IQueryable<T>)(object)supplies;
        }
        return query.Where((await OwnerRuleAsync<T>(action, ct)).Filter);
    }

    public async Task<bool> AllowsRowAsync<T>(T row, string action, CancellationToken ct) where T : BaseEntity
    {
        var entity = typeof(T).Name;
        if (row is PreFactor preFactor) return await AllowsPreFactorAsync(preFactor, action, ct);
        if (row is Factor factor) return await AllowsFactorAsync(factor, action, ct);
        if (row is Customer || row is Deal) return await CanAsync(entity, action, row.Id, ct);

        if (action != "View" && !await AllowsRowAsync(row, "View", ct)) return false;
        if (WarehouseEnforced && IsWarehouseEntity(entity))
            return await CanAsync(entity, action, row.Id, ct);
        if (row is Carizo || row is CallRecording || row is Contact || row is Agent || row is Report)
            return await CanAsync(entity, action, row.Id, ct);
        if (row is Supply) return await CanAsync(entity, action, row.Id, ct);
        return (await OwnerRuleAsync<T>(action, ct)).Allows(row);
    }

    private async Task<bool> CanRowAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity
    {
        query = await ApplyAsync(query, action, ct);
        return await query.AnyAsync(ct);
    }

    public async Task<bool> CanAsync(string entity, string action, Guid id, CancellationToken ct)
    {

        if (id == Guid.Empty) return false;
        if (entity == "Customer") return await CanCustomerAsync(id, action, ct);
        if (entity == "Deal") return await CanDealAsync(id, action, ct);
        if (entity == "PreFactor")
        {
            var q = await PreFactorsAsync(db.PreFactors.AsNoTracking().Where(p => p.Id == id), action, ct);
            return await q.AnyAsync(ct);
        }
        if (entity == "Factor")
        {
            var q = await FactorsAsync(db.Factors.AsNoTracking().Where(f => f.Id == id), action, ct);
            return await q.AnyAsync(ct);
        }
        return entity switch
        {
            "OrderHead" => await CanRowAsync(db.OrderHeads.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Supply" => await CanRowAsync(db.Supplies.AsNoTracking().Where(x => x.Id == id), action, ct),
            "SupplyFactor" => await CanRowAsync(db.SupplyFactors.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Accountancy" => await CanRowAsync(db.Accountancies.AsNoTracking().Where(x => x.Id == id), action, ct),
            "RequestAmount" => await CanRowAsync(db.RequestAmounts.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Payment" => await CanRowAsync(db.Payments.AsNoTracking().Where(x => x.Id == id), action, ct),
            "BankAccount" => await CanRowAsync(db.BankAccounts.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Checkbook" => await CanRowAsync(db.Checkbooks.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Check" => await CanRowAsync(db.Checks.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Transfer" => await CanRowAsync(db.Transfers.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Cashier" => await CanRowAsync(db.Cashiers.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Cash" => await CanRowAsync(db.Cashes.AsNoTracking().Where(x => x.Id == id), action, ct),
            "BaseCash" => await CanRowAsync(db.BaseCashes.AsNoTracking().Where(x => x.Id == id), action, ct),
            "BaseCenterCash" => await CanRowAsync(db.BaseCenterCashes.AsNoTracking().Where(x => x.Id == id), action, ct),
            "CashGroup" => await CanRowAsync(db.CashGroups.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Warehouse" => await CanRowAsync(db.Warehouses.AsNoTracking().Where(x => x.Id == id), action, ct),
            "WarehouseProduct" => await CanRowAsync(db.WarehouseProducts.AsNoTracking().Where(x => x.Id == id), action, ct),
            "WarehouseTransaction" => await CanRowAsync(db.WarehouseTransactions.AsNoTracking().Where(x => x.Id == id), action, ct),
            "WarehouseVoucher" => await CanRowAsync(db.WarehouseVouchers.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Agent" => await CanRowAsync(db.Agents.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Contact" => await CanRowAsync(db.Contacts.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Contract" => await CanRowAsync(db.Contracts.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Carizo" => await CanRowAsync(db.Carizos.AsNoTracking().Where(x => x.Id == id), action, ct),
            "Report" => await CanRowAsync(db.Reports.AsNoTracking().Where(x => x.Id == id), action, ct),
            "CallRecording" => await CanRowAsync(db.CallRecordings.AsNoTracking().Where(x => x.Id == id), action, ct),
            _ => false
        };
    }

}
