#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Orders.Entities;
using CRM.Core.Domain.Orders.Enums;
using CRM.Core.Domain.Orders.Repositories;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Enum;
using CRM.Core.Domain.Querying;
using CRM.Infrastructures.Sql.Querying;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CRM.Infrastructures.Sql.Orders.Repositories;
public sealed class OrderRepository(CRMContextDb db, CRM.Core.Domain.AccessCatalog.Repositories.IDocumentAccess access) : IOrderRepository, IAsyncDisposable
{
    private IDbContextTransaction? transaction;
    public async Task<bool?> GetCatalogHeadAccessAsync(Guid id, string action, CancellationToken ct)
    {
        if (!access.IsEnforced("OrderHead")) return null;
        var query = await access.ApplyAsync(db.OrderHeads.AsNoTracking().Where(h => h.Id == id && !h.IsDeleted), "View", ct);
        if (action != "View") query = await access.ApplyAsync(query, action, ct);
        return await query.AnyAsync(ct);
    }

    public async Task<bool> CanCreateHeadsAsync(IReadOnlyCollection<Guid?> parentIds, CancellationToken ct)
    {
        if (parentIds.Count == 0) return true;
        if (parentIds.Any(id => !id.HasValue) && !await access.HasAsync("OrderHead", "Create", ct)) return false;
        foreach (var page in parentIds.OfType<Guid>().Distinct().Chunk(1000))
        {
            var rows = await access.ApplyOrderCreationPreFactorsAsync(
                db.PreFactors.AsNoTracking().Where(row => page.Contains(row.Id)), ct);
            if (await rows.CountAsync(ct) != page.Length) return false;
        }
        return await access.IsWriteAuthorityCurrentAsync(ct);
    }

    public async Task<List<OrderHead>> GetHeadsByPreFactorAsync(Guid id, bool undelivered, CancellationToken ct) => await (await access.ApplyPreFactorRelatedViewAsync(db.OrderHeads.AsNoTracking().Where(h => !h.IsDeleted && h.Prefactor == id && (!undelivered || h.Status != OrderHeadStatusEnum.تحویل_شده)), ct)).Include(h => h.Orders).Include(h => h.Deal).ToListAsync(ct);
    public async Task<List<OrderHead>> GetHeadsByDealAsync(Guid id, CancellationToken ct) => await (await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct)).Where(h => h.DealId == id).Include(h => h.Deal).ToListAsync(ct);
    public async Task<List<OrderOption>> GetPreFactorOptionsAsync(Guid id, CancellationToken ct) => await (await access.ApplyOrderCreationPreFactorsAsync(db.PreFactors.AsNoTracking(), ct)).Where(p => p.CustomerId == id && !p.IsDeleted &&
        (p.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مدیر_فروش || p.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مالی ||
         p.Pftype == (int)PreFactorEnum.در_انتظار_تولید)).Select(p => new OrderOption(p.Id, p.SerialNumber.ToString())).ToListAsync(ct);
    public async Task<List<OrderOption>> GetFactorOptionsAsync(Guid id, CancellationToken ct) => await (await access.FactorsAsync(db.Factors.AsNoTracking(), "View", ct)).Where(p => p.CustomerId == id).Select(p => new OrderOption(p.Id, p.SerialNumber.ToString())).ToListAsync(ct);
    public async Task<List<OrderOption>> GetCustomerOptionsAsync(CancellationToken ct)
    {
        var customers = await access.CustomersAsync(db.Customers.AsNoTracking(), "View", ct);
        return await customers.Where(customer => (int)customer.RoleType == 1 || (int)customer.RoleType == 3)
            .Select(customer => new OrderOption(customer.Id, customer.CompanyName + " " + customer.AgentName + " _ (کد مشتری  " + customer.CustomerCode + ")"))
            .ToListAsync(ct);
    }

    public async Task<List<OrderHead>> GetBoardAsync(QueryFilter filter, int invoiceStatus, CancellationToken ct)
    {
        var query = await access.ApplyAsync(db.OrderHeads.AsNoTracking().Include(h => h.RequestAmountOrderHeads).OrderByDescending(h => h.CreateDate), "View", ct);
        if (!string.IsNullOrEmpty(filter.Search))
        {
            var val = filter.Search;
            query = query.Where(h => h.CustomerTxt.Contains(val) || h.OrderNumber.ToString() == val || h.PrefactorSer.ToString() == val || h.CustomerCode.ToString() == val);
        }

        if (invoiceStatus == 1)
            query = query.Where(h => db.PreFactors.Any(p => p.Id == h.Prefactor && p.Factors.Count > 0));
        if (invoiceStatus == 2)
            query = query.Where(h => !db.PreFactors.Any(p => p.Id == h.Prefactor && p.Factors.Count > 0));
        query = query.ApplyFilter(filter, h => h.Customer, h => h.OrderDateMildi, h => h.UserCreatorID);
        if (!filter.HasFilter && string.IsNullOrEmpty(filter.Search))
            query = query.Where(h => h.OrderDateMildi > new DateTime(2025, 3, 21)).Take(200);
        return await query.Include(h => h.Deal).ToListAsync(ct);
    }

    public async Task<Dictionary<Guid, OrderHead>> GetEditableHeadsAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var query = await access.ApplyAsync(db.OrderHeads.AsNoTracking().Where(row => !row.IsDeleted && ids.Contains(row.Id)), "Edit", ct);
        return await query.Include(row => row.Orders).ToDictionaryAsync(row => row.Id, ct);
    }

    public Task<OrderHead?> GetHeadAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.OrderHeads : db.OrderHeads.AsNoTracking()).Include(h => h.Orders).FirstOrDefaultAsync(h => h.Id == id, ct);
    public Task<Order?> GetItemAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.Orders : db.Orders.AsNoTracking()).FirstOrDefaultAsync(o => o.Id == id, ct);
    public Task<List<PreFactorItem>> GetMissingItemsAsync(Guid pfId, CancellationToken ct) => db.PreFactorItems.AsNoTracking().Where(i => i.PrefactorId == pfId && i.IsInProduction && !db.OrderHeads.Where(h => h.Prefactor == pfId).SelectMany(h => h.Orders).Any(o => o.PreFactorItemId == i.Id)).ToListAsync(ct);
    public async Task<List<Guid>> GetVisibleHeadIdsAsync(CancellationToken ct) => await (await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct)).Select(h => h.Id).ToListAsync(ct);
    public async Task<List<OrderHead>> SelectHeadsAsync(HeadSelection selection, CancellationToken ct)
    {
        var query = await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct);
        if (selection.FilterIds != null)
            query = query.Where(h => selection.FilterIds.Contains(h.Id));
        query = query.OrderByDescending(h => selection.SelectedIds.Contains(h.Id)).ThenByDescending(h => h.CreateDate);
        if (!string.IsNullOrEmpty(selection.Search))
        {
            var val = selection.Search;
            var number = int.TryParse(val, out var parsed) ? parsed : 0;
            query = query.Where(h => h.CustomerTxt.Contains(val) || h.OrderNumber == number || h.PrefactorSer == number || h.CustomerCode == number);
        }
        else
            query = query.Take(50);
        return await query.ToListAsync(ct);
    }

    public Task<bool> AllowMultipleSelectionAsync(CancellationToken ct) => db.ASettings.Select(s => s.MultiSelectOrderHeadsInRequestAmount).FirstOrDefaultAsync(ct);
    public async Task<OrderTableResult> GetItemTableAsync(Guid id, TableRequest request, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking().Where(o => o.OrderHeadId == id);
        var count = await query.CountAsync(ct);
        query = request.SortDirection == "asc" ? query.OrderBy(o => o.CreateDate) : query.OrderByDescending(o => o.CreateDate);
        return new(request.Draw, count, count, await query.Skip(request.Start).Take(request.Length).ToListAsync(ct));
    }

    public async Task<OrderHeadTableResult> GetHeadTableAsync(TableRequest request, CancellationToken ct)
    {
        var query = await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct);
        if (!string.IsNullOrEmpty(request.Search))
            query = query.Where(h => h.CustomerTxt.Contains(request.Search));
        var count = await query.CountAsync(ct);
        query = (request.SortColumn, request.SortDirection) switch
        {
            ("OrderNumber", "asc") => query.OrderBy(h => h.OrderNumber),
            ("OrderNumber", _) => query.OrderByDescending(h => h.OrderNumber),
            (_, "asc") => query.OrderBy(h => h.CreateDate),
            _ => query.OrderByDescending(h => h.CreateDate)};
        if (request.Length != -1)
            query = query.Skip(request.Start).Take(request.Length);
        return new(request.Draw, count, count, await query.ToListAsync(ct));
    }

    public async Task<OrderPrintData> GetPrintDataAsync(Guid id, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking().Include(c => c.CompanyFiles).FirstOrDefaultAsync(ct);
        var head = await GetHeadAsync(id, false, ct);
        var pf = head == null ? null : await db.PreFactors.AsNoTracking().IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == head.Prefactor, ct);
        return new(company, head, pf);
    }

    public async Task<string?> GetCustomerMobileAsync(OrderHead head, CancellationToken ct)
    {
        return head.Customer.HasValue ? await db.Customers.Where(c => c.Id == head.Customer).Select(c => c.Mobile).FirstOrDefaultAsync(ct) : await db.Deals.Where(d => d.Id == head.DealId).Select(d => d.MobileNumber).FirstOrDefaultAsync(ct);
    }

    public async Task SaveHeadAsync(OrderHead head, bool create, CancellationToken ct)
    {
        if (create ? await OrderFinancialLock.IsClosedAsync(db, head.Prefactor, head.DealId, ct)
            : !await OrderFinancialLock.Unlocked(db.OrderHeads.AsNoTracking().Where(row => row.Id == head.Id), db).AnyAsync(ct))
            throw new InvalidOperationException("The production order is financially locked.");
        if (create)
        {
            db.OrderHeads.Add(head);
            return;
        }

        var current = await db.OrderHeads.Include(h => h.Orders).FirstAsync(h => h.Id == head.Id, ct);
        db.Entry(current).CurrentValues.SetValues(head);
        db.Entry(current).Property(h => h.OrderNumber).IsModified = false;
        foreach (var item in head.Orders ?? [])
        {
            var existing = current.Orders.FirstOrDefault(i => i.Id == item.Id);
            if (existing == null)
            {
                item.OrderHeadId = current.Id;
                current.Orders.Add(item);
            }
            else
                db.Entry(existing).CurrentValues.SetValues(item);
        }
    }

    public async Task SaveItemAsync(Order item, bool create, CancellationToken ct)
    {
        if (create)
            db.Orders.Add(item);
        else
        {
            var current = await db.Orders.FirstAsync(o => o.Id == item.Id, ct);
            db.Entry(current).CurrentValues.SetValues(item);
            foreach (var field in new[]
            {
                "CreateDate",
                "CreateDateTxt"
            }

            )
                db.Entry(current).Property(field).IsModified = false;
        }
    }

    public async Task TouchDealAsync(Guid id, DateTime time, string text, CancellationToken ct)
    {
        var deal = await db.Deals.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (deal != null)
        {
            deal.ModifyDate = time;
            deal.ModifyDateTxt = text;
        }
    }

    public async Task BeginAsync(CancellationToken ct)
    {
        transaction = await db.Database.BeginTransactionAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
    public async Task CommitAsync(CancellationToken ct)
    {
        if (transaction != null)
            await transaction.CommitAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (transaction != null)
            await transaction.DisposeAsync();
    }
}
