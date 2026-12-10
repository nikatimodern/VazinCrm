#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Cashes.Enums;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.ExternalSoftwares.Entites;
using CRM.Core.Domain.ExternalSoftwares.Enums;
using CRM.Core.Domain.Querying;
using CRM.Core.Domain.Cashes.Repositories;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Infrastructures.Sql.Querying;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CRM.Infrastructures.Sql.Cashes.Repositories;
public sealed class CashRepository(CRMContextDb db, CRM.Core.Domain.AccessCatalog.Repositories.IDocumentReadAccess access) : ICashRepository, IAsyncDisposable
{
    private IDbContextTransaction? transaction;
    public Task<Cash?> GetAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.Cashes : db.Cashes.AsNoTracking()).Include(c => c.CashOrderHeads).Include(c => c.CostCenter).Include(c => c.CostTitle).Include(c => c.CashExternalSoftwares).FirstOrDefaultAsync(c => c.Id == id, ct);
    private async Task<IQueryable<Cash>> VisibleCashesAsync(CancellationToken ct)
    {
        var query = await access.ApplyAsync(db.Cashes.AsNoTracking(), "View", ct);
        if (access.IsEnforced("BankAccount"))
        {
            var banks = await access.ApplyAsync(db.BankAccounts.AsNoTracking(), "View", ct);
            query = query.Where(c => !c.BankAccountId.HasValue || banks.Any(b => b.Id == c.BankAccountId.Value));
        }
        return query;
    }

    public async Task<CashDetail?> GetDetailAsync(Guid id, CancellationToken ct)
    {
        var query = await VisibleCashesAsync(ct);
        var orders = await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct);
        var attachments = await access.ApplyAsync(db.Attachments.AsNoTracking().Where(a => !a.IsDeleted && a._AttachType == _AttachType.Cash), "View", ct);
        return await query.Where(c => c.Id == id).Select(c => new CashDetail(c,
            c.CashOrderHeads.Where(o => orders.Any(h => h.Id == o.OrderHeadId)).Select(o => o.OrderHead.OrderNumber).ToList(),
            attachments.Where(a => a.EntityId == c.Id).ToList())).FirstOrDefaultAsync(ct);
    }
    public Task<Cashier?> GetCashierAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.Cashiers : db.Cashiers.AsNoTracking()).Include(c => c.CashierExternalSoftwares).FirstOrDefaultAsync(c => c.Id == id, ct);
    public Task<BaseCash?> GetBaseAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.BaseCashes : db.BaseCashes.AsNoTracking()).FirstOrDefaultAsync(c => c.Id == id, ct);
    public Task<CashGroup?> GetGroupAsync(Guid id, CancellationToken ct) => db.CashGroups.FirstOrDefaultAsync(g => g.Id == id, ct);
    public Task<List<Cash>> GetGroupItemsAsync(Guid id, bool export, CancellationToken ct)
    {
        var query = db.Cashes.Where(c => c.CashGroupId == id);
        if (export)
            query = query.Include(c => c.CashGroup).Include(c => c.CostCenter).Include(c => c.CostTitle).Include(c => c.BankAccount).OrderBy(c => c.CreateDate);
        return query.ToListAsync(ct);
    }

    public Task<List<Cash>> GetDraftsAsync(string userId, CancellationToken ct)
    {
        var owner = Guid.Parse(userId);
        return db.Cashes.Where(c => c.Status == CashStatusEnum.ثبت_موقت && db.Cashiers.Any(k => k.Id == c.CashierId && k.UserId == owner)).ToListAsync(ct);
    }
    public Task<List<Cash>> GetByIdsAsync(List<Guid> ids, CancellationToken ct) => db.Cashes.Where(c => ids.Contains(c.Id)).ToListAsync(ct);
    public Task<Accountancy?> GetDebitAsync(Guid id, CancellationToken ct) => db.Accountancies.FirstOrDefaultAsync(a => a.CashId == id, ct);
    public async Task<List<CashOption<Guid>>> GetCentersAsync(CancellationToken ct) => await (await access.ApplyAsync(db.BaseCenterCashes.AsNoTracking(), "View", ct)).Select(c => new CashOption<Guid>(c.Id, c.Title)).ToListAsync(ct);
    public async Task<bool> CanViewSupplyTitlesAsync(CancellationToken ct) => await (await access.ApplyAsync(db.BaseCashes.AsNoTracking(), "View", ct)).AnyAsync(row => row.BaseCashType == BaseCashTypeEnum.تامین, ct);
    public async Task<List<CashOption<Guid>>> GetTitlesAsync(bool supply, CancellationToken ct) => await (await access.ApplyAsync(db.BaseCashes.AsNoTracking(), "View", ct)).Where(c => supply ? c.BaseCashType == BaseCashTypeEnum.تامین || c.BaseCashType == BaseCashTypeEnum.عمومی : c.BaseCashType == BaseCashTypeEnum.عمومی).Select(c => new CashOption<Guid>(c.Id, c.CostTitle)).ToListAsync(ct);
    public async Task<List<CashOption<Guid>>> GetOwnCashiersAsync(string userId, CancellationToken ct)
    {
        var id = Guid.Parse(userId);
        return await (await access.ApplyAsync(db.Cashiers.AsNoTracking(), "View", ct)).Where(c => c.UserId == id).Select(c => new CashOption<Guid>(c.Id, c.Title)).ToListAsync(ct);
    }

    public async Task<List<CashierOption>> GetCashierOptionsAsync(string userId, bool useEntityId, CancellationToken ct)
    {
        var id = Guid.Parse(userId);
        return await (await access.ApplyAsync(db.Cashiers.AsNoTracking(), "View", ct)).Select(c => new CashierOption(useEntityId ? c.Id : c.UserId, useEntityId ? c.UserTxt + " - " + c.Title : c.UserTxt, c.UserId == id)).ToListAsync(ct);
    }

    // Internal balance validation uses all active ledger entries. Public reads must not disclose a partial balance.
    private IQueryable<CashierBalanceDto> Balances(IQueryable<Cashier> cashiers, IQueryable<Accountancy> entries)
    {
        entries = entries.Where(a => a.InvoiceType == InvoiceTypeEnum.تنخواه);
        return cashiers.Select(c => new CashierBalanceDto
        {
            CashierId = c.Id,
            Title = c.Title,
            TotalCredit = entries.Where(a => a.CashierId == c.Id && a.AccType == AcEnum.واریزی && a.Status == AccStatusEnum.تایید_شده && a.Accepted == true).Sum(a => a.credit) ?? 0m,
            ApprovedDebit = entries.Where(a => a.CashierId == c.Id && a.AccType == AcEnum.بدهکاری && a.Status == AccStatusEnum.تایید_شده && a.Accepted == true).Sum(a => a.debit) ?? 0m,
            PendingDebit = entries.Where(a => a.CashierId == c.Id && a.AccType == AcEnum.بدهکاری && (a.Status != AccStatusEnum.تایید_شده || a.Accepted != true)).Sum(a => a.debit) ?? 0m,
            PreventOverdraft = db.ASettings.Any(x => x.PreventCashierOverdraft)
        });
    }

    public Task<CashierBalanceDto?> GetBalanceAsync(Guid cashierId, CancellationToken ct) =>
        Balances(db.Cashiers.AsNoTracking().Where(c => c.Id == cashierId), db.Accountancies.AsNoTracking()).FirstOrDefaultAsync(ct);

    private async Task<IQueryable<CashierBalanceDto>> VisibleBalancesAsync(CancellationToken ct)
    {
        var cashiers = await access.ApplyAsync(db.Cashiers.AsNoTracking(), "View", ct);
        var all = db.Accountancies.AsNoTracking().Where(a => a.InvoiceType == InvoiceTypeEnum.تنخواه);
        var visible = await access.ApplyAsync(all, "View", ct);
        cashiers = cashiers.Where(c => !all.Any(a => a.CashierId == c.Id && !visible.Any(v => v.Id == a.Id)));
        return Balances(cashiers, visible);
    }

    public async Task<CashierBalanceDto?> GetVisibleBalanceAsync(Guid cashierId, CancellationToken ct) =>
        await (await VisibleBalancesAsync(ct)).FirstOrDefaultAsync(x => x.CashierId == cashierId, ct);

    public async Task<List<CashierBalanceDto>> GetBalancesAsync(Guid userId, CancellationToken ct) =>
        await (await VisibleBalancesAsync(ct)).Where(x => db.Cashiers.Any(c => c.Id == x.CashierId && c.UserId == userId)).OrderBy(x => x.Title).ToListAsync(ct);

    public async Task<bool> HasCashierHistoryAsync(Guid cashierId, CancellationToken ct) =>
        await db.Accountancies.AnyAsync(a => a.CashierId == cashierId, ct)
        || await db.Cashes.AnyAsync(c => c.CashierId == cashierId, ct)
        || await db.RequestAmounts.AnyAsync(r => r.TargetPersonId == cashierId && r.RequestAmountType == CRM.Core.Domain.RequestAmounts.Enums.RequestAmountTypeEnum.تنخواه, ct);

    // Deletion is a soft delete; historical deleted records remain linked for audit.
    public async Task<bool> HasCashierActiveTransactionsAsync(Guid cashierId, CancellationToken ct) =>
        await db.Accountancies.AnyAsync(a => a.CashierId == cashierId, ct)
        || await db.Cashes.AnyAsync(c => c.CashierId == cashierId, ct);

    public Task<bool> HasCashierActiveRequestsAsync(Guid cashierId, CancellationToken ct) =>
        db.RequestAmounts.AnyAsync(r => r.TargetPersonId == cashierId && r.RequestAmountType == CRM.Core.Domain.RequestAmounts.Enums.RequestAmountTypeEnum.تنخواه, ct);

    public Task<bool> IsMappedAsync(Guid cashId, CancellationToken ct) =>
        db.ExternalMappings.AnyAsync(x => x.EntityId == cashId && x.EntityName == nameof(Cash) && x.MapType == ExternalMappingTypeEnum.تنخواه, ct);

    public Task<List<int>> GetUsedVoucherNumbersAsync(int start, int count, CancellationToken ct)
    {
        var end = start + count - 1;
        return db.Cashes.Where(c => c.PaymentVoucherNumber != null && c.PaymentVoucherNumber >= start && c.PaymentVoucherNumber <= end).Select(c => c.PaymentVoucherNumber!.Value).OrderBy(c => c).ToListAsync(ct);
    }

    public Task<bool> IsDuplicateBaseAsync(BaseCash item, CancellationToken ct) => db.BaseCashes.AnyAsync(c => c.Id != item.Id && (c.MoeinCode == item.MoeinCode || c.CostTitle.Trim() == item.CostTitle.Trim()), ct);
    public void Add(Cash item) => db.Cashes.Add(item);
    public void Apply(Cash current, Cash input)
    {
        db.Entry(current).CurrentValues.SetValues(input);
        db.Entry(current).Property(c => c.Serial).IsModified = false;
        current.CashOrderHeads = input.CashOrderHeads;
        db.RemoveRange(current.CashExternalSoftwares);
        current.CashExternalSoftwares = input.CashExternalSoftwares;
    }

    public void AddCashier(Cashier item) => db.Cashiers.Add(item);
    public void RemoveCashierMappings(Cashier item) => db.CashierExternalSoftwares.RemoveRange(item.CashierExternalSoftwares);
    public void SaveBase(BaseCash item, bool create)
    {
        if (create)
            db.BaseCashes.Add(item);
        else
            db.BaseCashes.Update(item);
    }

    public void AddGroup(CashGroup item) => db.CashGroups.Add(item);
    public void RemoveGroup(CashGroup item) => db.CashGroups.Remove(item);
    public void AddDebit(Accountancy item) => db.Accountancies.Add(item);
    public void RemoveDebit(Accountancy item) => db.Accountancies.Remove(item);
    public void SaveAttachments(IList<Attachment> items) => db.Attachments.UpdateRange(items);
    public async Task BeginAsync(CancellationToken ct)
    {
        transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
    public async Task CommitAsync(CancellationToken ct)
    {
        if (transaction != null)
            await transaction.CommitAsync(ct);
    }

    public async Task RollbackAsync(CancellationToken ct)
    {
        if (transaction != null)
            await transaction.RollbackAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (transaction != null)
            await transaction.DisposeAsync();
    }

    public async Task<CashListTable> GetTableAsync(TableRequest table, QueryFilter filter, string userId, bool readAll, int searchNumber, CancellationToken ct)
    {
        var draw = table.Draw;
        var start = table.Start;
        var length = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var searchValue = table.Search;
        var isExported = false;
        var query = await VisibleCashesAsync(ct);
        var visibleGroups = await access.ApplyAsync(db.CashGroups.AsNoTracking(), "View", ct);
        if (Guid.TryParse(filter.EntityId, out var groupId))
        {
            query = query.Where(f => f.CashGroupId == groupId && visibleGroups.Any(g => g.Id == groupId));
        }

        if (!access.IsEnforced("Cash") && !readAll)
        {
            var ownerId = Guid.Parse(userId);
            query = query.Where(f => db.Cashiers.Any(c => c.Id == f.CashierId && c.UserId == ownerId));
        }
        else
        {
            query = query.Where(f => f.Status != CashStatusEnum.ثبت_موقت || f.UserCreatorID == userId || db.Cashiers.Any(c => c.Id == f.CashierId && c.UserId == Guid.Parse(userId)));
        }

        if (!string.IsNullOrEmpty(searchValue))
        {
            query = query.Where(f => f.Amount == searchNumber || f.Serial == searchNumber || f.CostDescription.Contains(searchValue) || f.CostCenterTxt.Contains(searchValue) || f.CostTitleTxt.Contains(searchValue));
        }

        if (filter.HasFilter)
        {
            query = query.ApplyFilter(filter, null, d => d.CreateDate, f => f.UserCreatorID);
        }

        query = filter.Type switch
        {
            1 => query.Where(f => f.Status == CashStatusEnum.در_دست_تایید),
            2 => query.Where(f => f.Status == CashStatusEnum.تایید_شده),
            _ => query
        };
        var recordsTotal = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(sortColumn) && !string.IsNullOrEmpty(sortColumnDirection))
        {
            var isAscending = sortColumnDirection == "asc";
            query = sortColumn switch
            {
                "serial" => isAscending ? query.OrderBy(f => f.Serial) : query.OrderByDescending(f => f.Serial),
                "createDateTxt" => isAscending ? query.OrderBy(f => f.CreateDate) : query.OrderByDescending(f => f.CreateDate),
                "costTitleTxt" => isAscending ? query.OrderBy(f => f.CostTitleTxt) : query.OrderByDescending(f => f.CostTitleTxt),
                "costCenterTxt" => isAscending ? query.OrderBy(f => f.CostCenterTxt) : query.OrderByDescending(f => f.CostCenterTxt),
                "costDate" => isAscending ? query.OrderBy(f => f.CostDateMiladi) : query.OrderByDescending(f => f.CostDateMiladi),
                "amount" => isAscending ? query.OrderBy(f => f.Amount) : query.OrderByDescending(f => f.Amount),
                "fee" => isAscending ? query.OrderBy(f => f.Fee) : query.OrderByDescending(f => f.Fee),
                "totalAmount" => isAscending ? query.OrderBy(f => f.Amount + f.Fee) : query.OrderByDescending(f => f.Amount + f.Fee),
                "costDescription" => isAscending ? query.OrderBy(f => f.CostDescription) : query.OrderByDescending(f => f.CostDescription),
                "userCreator" => isAscending ? query.OrderBy(f => f.UserCreator) : query.OrderByDescending(f => f.UserCreator),
                "paymentVoucherNumber" => isAscending ? query.OrderBy(f => f.CashGroup == null).ThenBy(f => f.PaymentVoucherNumber) : query.OrderBy(f => f.CashGroup == null).ThenByDescending(f => f.PaymentVoucherNumber),
                _ => query
            };
        }

        if (length != -1)
            query = query.Skip(start).Take(length);
        object cashierBalance = null;
        var data = await query.ToListAsync(ct);
        if (data.Count == 0)
            return new(draw, recordsTotal, recordsTotal, data, isExported, cashierBalance);

        var pageIds = data.Select(cash => cash.Id).ToArray();
        // Reuse the authorized result IDs; do not read mappings for other pages.
        var mappedCash = await db.ExternalMappings.AsNoTracking()
            .Where(f => f.MapType == ExternalMappingTypeEnum.تنخواه && f.EntityName == nameof(Cash)
                && pageIds.Contains(f.EntityId))
            .Select(f => new { f.EntityId, SoftwareTitle = f.ExternalSoftware.Title }).ToListAsync(ct);
        var softwareTitles = mappedCash.GroupBy(f => f.EntityId).ToDictionary(g => g.Key, g => g.Select(f => f.SoftwareTitle).Distinct().ToList());
        foreach (var cash in data)
        {
            cash.ExternalSoftwareTitles = softwareTitles.GetValueOrDefault(cash.Id);
        }

        await AppendOrderHeadNumbersToCashDescriptions(data, ct);
        return new(draw, recordsTotal, recordsTotal, data, isExported, cashierBalance);
    }

    private async Task AppendOrderHeadNumbersToCashDescriptions(List<Cash> cashes, CancellationToken ct)
    {
        var cashIds = cashes.Select(x => x.Id).ToList();
        var visibleOrders = await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct);
        var orderNumbers = await db.CashOrderHeads.AsNoTracking().Where(x => cashIds.Contains(x.CashId) && visibleOrders.Any(o => o.Id == x.OrderHeadId)).Select(x => new { x.CashId, x.OrderHead.OrderNumber }).ToListAsync(ct);
        var orderNumbersLookup = orderNumbers.ToLookup(x => x.CashId, x => x.OrderNumber);
        foreach (var cash in cashes)
        {
            var numbers = orderNumbersLookup[cash.Id].ToList();
            if (numbers.Count > 0)
            {
                cash.CostDescription += Environment.NewLine + $"(حواله تولید: {string.Join("، ", numbers)})";
            }
        }
    }

    public async Task<CashTable<CashGroupRow>> GetGroupTableAsync(TableRequest table, string userId, bool readAll, int searchNumber, CancellationToken ct)
    {
        var draw = table.Draw;
        var start = table.Start;
        var length = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var searchValue = table.Search;
        var baseQuery = await access.ApplyAsync(db.CashGroups.AsNoTracking(), "View", ct);
        var visibleCashes = await VisibleCashesAsync(ct);
        baseQuery = baseQuery.Where(g => !g.Cashes.Any(c => !visibleCashes.Any(v => v.Id == c.Id)));
        if (!access.IsEnforced("CashGroup") && !readAll)
        {
            var ownerId = Guid.Parse(userId);
            baseQuery = baseQuery.Where(g => g.Cashes.Any() && g.Cashes.All(c => db.Cashiers.Any(k => k.Id == c.CashierId && k.UserId == ownerId)));
        }
        else
        {
            baseQuery = baseQuery.Where(g => g.Cashes.Any(c => c.Status != CashStatusEnum.ثبت_موقت) || g.Cashes.Any(c => c.UserCreatorID == userId));
        }

        var query = baseQuery.Select(g => new CashGroupRow { CashGroupId = g.Id, GroupNumber = g.GroupNumber, UserCreator = g.UserCreator, CreateDate = g.CreateDate, CreateDateTxt = g.CreateDateTxt, ItemsCount = g.Cashes.Count, TotalAmount = g.Cashes.Sum(c => c.Amount + c.Fee), Status = g.Cashes.All(c => c.Status == CashStatusEnum.تایید_شده) ? CashStatusEnum.تایید_شده : CashStatusEnum.در_دست_تایید, StatusTxt = g.Cashes.All(c => c.Status == CashStatusEnum.تایید_شده) ? "تایید شده" : "در دست تایید" });
        if (!string.IsNullOrEmpty(searchValue))
        {
            query = query.Where(f => f.GroupNumber == searchNumber || f.UserCreator.Contains(searchValue));
        }

        var recordsTotal = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(sortColumn) && !string.IsNullOrEmpty(sortColumnDirection))
        {
            var isAscending = sortColumnDirection == "asc";
            query = sortColumn switch
            {
                "groupNumber" => isAscending ? query.OrderBy(f => f.GroupNumber) : query.OrderByDescending(f => f.GroupNumber),
                "createDateTxt" => isAscending ? query.OrderBy(f => f.CreateDate) : query.OrderByDescending(f => f.CreateDate),
                "userCreator" => isAscending ? query.OrderBy(f => f.UserCreator) : query.OrderByDescending(f => f.UserCreator),
                "itemsCount" => isAscending ? query.OrderBy(f => f.ItemsCount) : query.OrderByDescending(f => f.ItemsCount),
                "totalAmount" => isAscending ? query.OrderBy(f => f.TotalAmount) : query.OrderByDescending(f => f.TotalAmount),
                _ => query
            };
        }
        else
        {
            query = query.OrderByDescending(x => x.CreateDate);
        }

        if (length != -1)
            query = query.Skip(start).Take(length);
        var data = await query.ToListAsync(ct);
        return new(draw, recordsTotal, recordsTotal, data);
    }

    public async Task<CashTable<CashierRow>> GetCashierTableAsync(TableRequest table, CancellationToken ct)
    {
        var draw = table.Draw;
        var start = table.Start;
        var length = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var searchValue = table.Search;
        var cashiers = await access.ApplyAsync(db.Cashiers.AsNoTracking(), "View", ct);
        var accountancies = await access.ApplyAsync(db.Accountancies.AsNoTracking(), "View", ct);
        var query = from c in cashiers
                    join balance in Balances(cashiers, accountancies) on c.Id equals balance.CashierId
                    select new CashierRow
                    {
                        Cashier = c,
                        CashierMappings = c.CashierExternalSoftwares.Select(m => new CashierMappingRow { SoftwareTitle = m.ExternalSoftware.Title, TafsiliCode = m.TafsiliCode }).ToList(),
                        TotalCredit = balance.TotalCredit,
                        ApprovedDebit = balance.ApprovedDebit,
                        PendingDebit = balance.PendingDebit,
                        TotalDebit = balance.ApprovedDebit + balance.PendingDebit,
                        Balance = balance.TotalCredit - balance.ApprovedDebit - balance.PendingDebit,
                        IsAccepted = balance.PendingDebit == 0
                    };
        var recordsTotal = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(searchValue))
        {
            query = query.Where(x => x.Cashier.UserTxt.Contains(searchValue));
        }

        var recordsFiltered = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(sortColumn))
        {
            var asc = sortColumnDirection == "asc";
            query = sortColumn switch
            {
                "createDateTxt" => asc ? query.OrderBy(x => x.Cashier.CreateDate) : query.OrderByDescending(x => x.Cashier.CreateDate),
                "cashierTxt" => asc ? query.OrderBy(x => x.Cashier.UserTxt) : query.OrderByDescending(x => x.Cashier.UserTxt),
                _ => query.OrderByDescending(x => x.Cashier.CreateDate)};
        }

        if (length != -1)
            query = query.Skip(start).Take(length);
        var data = await query.ToListAsync(ct);
        var cashierIds = data.Select(x => x.Cashier.Id).ToArray();
        var incomplete = await db.Accountancies.AsNoTracking()
            .Where(a => a.InvoiceType == InvoiceTypeEnum.تنخواه && a.CashierId.HasValue && cashierIds.Contains(a.CashierId.Value) && !accountancies.Any(v => v.Id == a.Id))
            .Select(a => a.CashierId.Value).Distinct().ToListAsync(ct);
        foreach (var row in data.Where(x => incomplete.Contains(x.Cashier.Id)))
        {
            row.HasFullBalanceAccess = false;
            row.TotalCredit = row.TotalDebit = row.ApprovedDebit = row.PendingDebit = row.Balance = 0;
            row.IsAccepted = false;
        }
        return new(draw, recordsTotal, recordsFiltered, data);
    }

    public async Task<CashTable<BaseCash>> GetBaseTableAsync(TableRequest table, CancellationToken ct)
    {
        var draw = table.Draw;
        var start = table.Start;
        var length = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var searchValue = table.Search;
        var sortDirection = table.SortDirection;
        var query = await access.ApplyAsync(db.BaseCashes.AsNoTracking(), "View", ct);
        var recordsTotal = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(searchValue))
        {
            query = query.Where(t => t.MoeinCode.ToString().Contains(searchValue) || t.CostTitle.Contains(searchValue) || t.AccountTitle.Contains(searchValue) || t.CostItem.Contains(searchValue));
        }

        var recordsFiltered = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(sortColumn) && !string.IsNullOrEmpty(sortDirection))
        {
            var isAsc = sortDirection == "asc";
            query = sortColumn switch
            {
                "moeinCode" => isAsc ? query.OrderBy(c => c.MoeinCode) : query.OrderByDescending(c => c.MoeinCode),
                "costTitle" => isAsc ? query.OrderBy(c => c.CostTitle) : query.OrderByDescending(c => c.CostTitle),
                "accountTitle" => isAsc ? query.OrderBy(c => c.AccountTitle) : query.OrderByDescending(c => c.AccountTitle),
                _ => query.OrderByDescending(c => c.CreateDate)};
        }
        else
        {
            query = query.OrderByDescending(c => c.CreateDate);
        }

        if (length != -1)
            query = query.Skip(start).Take(length);
        var data = await query.ToListAsync(ct);
        return new(draw, recordsTotal, recordsFiltered, data);
    }
}
