#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.RequestAmounts.Enums;
using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.Payments.Enums;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Querying;
using CRM.Core.Domain.RequestAmounts.Repositories;
using CRM.Core.Domain.Customers.Enum;
using CRM.Core.Domain.Supplies.Models;
using CRM.Infrastructures.Sql.Querying;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CRM.Infrastructures.Sql.RequestAmounts.Repositories;
public sealed class RequestAmountRepository(CRMContextDb db, CRM.Core.Domain.AccessCatalog.Repositories.IDocumentReadAccess access) : IRequestAmountRepository, IAsyncDisposable
{
    private IDbContextTransaction? transaction;
    public Task<RequestAmount?> GetAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.RequestAmounts : db.RequestAmounts.AsNoTracking()).Include(r => r.RequestAmountOrderHeads).Include(r => r.RequestAmountSupplyFactor).Include(r => r.RequestAmountPayments).FirstOrDefaultAsync(r => r.Id == id, ct);
    public Task<List<RequestAmount>> GetByIdsAsync(List<Guid> ids, bool states, CancellationToken ct) => db.RequestAmounts.Include(r => r.RequestAmountPayments).Where(r => ids.Contains(r.Id) && (!states || r.RequestStatus == RequestStatusEnum.پرداخت_شده || r.RequestStatus == RequestStatusEnum.در_انتظار_پرداخت)).ToListAsync(ct);
    private async Task<IQueryable<RequestAmount>> VisibleRequestsAsync(IQueryable<RequestAmount> query, CancellationToken ct)
    {
        query = await access.ApplyAsync(query, "View", ct);
        if (access.IsEnforced("Cashier"))
        {
            var cashiers = await access.ApplyAsync(db.Cashiers.AsNoTracking(), "View", ct);
            query = query.Where(r => r.RequestAmountType != RequestAmountTypeEnum.تنخواه ||
                (r.TargetPersonId.HasValue && cashiers.Any(c => c.Id == r.TargetPersonId.Value)));
        }
        return query;
    }

    public async Task<int> GetPendingCartableCountAsync(CancellationToken ct)
    {
        var canApprove = await access.HasCapabilityAsync("RequestAmount", "Approve", ct);
        var canPay = await access.HasCapabilityAsync("RequestAmount", "Pay", ct);
        if (!canApprove && !canPay) return 0;

        var requests = await VisibleRequestsAsync(db.RequestAmounts.AsNoTracking(), ct);
        IQueryable<Guid>? pending = null;
        void Add(IQueryable<RequestAmount> rows)
        {
            var ids = rows.Select(row => row.Id);
            pending = pending == null ? ids : pending.Concat(ids);
        }

        if (canApprove)
        {
            var approvals = await access.ApplyAsync(requests, "Approve", ct);
            Add(approvals.Where(row => row.RequestStatus == RequestStatusEnum.در_انتظار_تایید_مدیرعامل));
            var dispatch = await access.ApplyAsync(approvals, "ChangeStatus", ct);
            Add(dispatch.Where(row => row.RequestStatus == RequestStatusEnum.در_انتظار_ارسال_به_مالی));
        }
        if (canPay)
        {
            var payable = await access.ApplyAsync(requests, "Pay", ct);
            Add(payable.Where(row => row.RequestStatus == RequestStatusEnum.در_انتظار_پرداخت));
        }
        // Statuses are disjoint, so UNION ALL preserves the former sum of counts.
        return pending == null ? 0 : await pending.CountAsync(ct);
    }

    public async Task<List<RequestAmount>> GetByPaymentAsync(Guid id, CancellationToken ct) => await (await VisibleRequestsAsync(db.RequestAmounts.AsNoTracking(), ct)).Include(r => r.RequestAmountPayments.Where(p => p.PaymentId == id)).Where(r => r.RequestAmountPayments.Any(p => p.PaymentId == id)).ToListAsync(ct);
    public Task<Payment?> GetPaymentAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.Payments : db.Payments.AsNoTracking()).Include(p => p.RequestAmountPayments).FirstOrDefaultAsync(p => p.Id == id, ct);
    public Task<Accountancy?> GetCashCreditAsync(Guid id, CancellationToken ct) => db.Accountancies.FirstOrDefaultAsync(a => a.RequestAmountId == id, ct);
    public Task<Guid?> GetCashierUserIdAsync(Guid cashierId, CancellationToken ct) =>
        db.Cashiers.AsNoTracking().Where(c => c.Id == cashierId).Select(c => (Guid?)c.UserId).FirstOrDefaultAsync(ct);

    public Task<string?> GetTargetPersonTextAsync(RequestAmountTypeEnum type, Guid targetPersonId, CancellationToken ct)
    {
        if (type == RequestAmountTypeEnum.تنخواه)
            return db.Cashiers.AsNoTracking().Where(c => c.Id == targetPersonId)
                .Select(c => c.UserTxt + " - " + c.Title).FirstOrDefaultAsync(ct);

        var persons = db.Customers.AsNoTracking().Where(c => c.Id == targetPersonId);
        if (type == RequestAmountTypeEnum.عودت_به_مشتری)
            persons = persons.Where(c => c.RoleType == RoleTypeEnum.مشتری || (int)c.RoleType == 3);
        else
            persons = persons.Where(c => c.RoleType == RoleTypeEnum.تامین_کننده || (int)c.RoleType == 3);

        return persons.Select(c => ((c.CompanyName ?? "") + " " + (c.AgentName ?? "")).Trim()).FirstOrDefaultAsync(ct);
    }

    public Task<bool> IsDestinationBankAccountValidAsync(Guid accountId, Guid targetPersonId, RequestAmountTargetKind kind, CancellationToken ct)
    {
        var account = db.BankAccounts.AsNoTracking()
            .Where(b => b.Id == accountId);
        // Cashier bank accounts have no CustomerId relationship; preserve their existing flow.
        if (kind == RequestAmountTargetKind.Cashier)
            return account.AnyAsync(b => b.BankAccountType == BankAccountTypeEnum.تنخواه_دار, ct);

        // For supplier/customer payments the account must belong to the exact person.
        // Dual-role people may have either of their supplier/customer account types.
        return account.AnyAsync(b => b.CustomerId == targetPersonId &&
            (b.BankAccountType == BankAccountTypeEnum.تامین_کننده ||
             b.BankAccountType == BankAccountTypeEnum.مشتری), ct);
    }

    public Task<decimal> GetPaidAmountAsync(Guid id, CancellationToken ct) => db.RequestAmountPayments.Where(p => p.RequestAmountId == id).SumAsync(p => p.Amount, ct);
    public Task<Dictionary<Guid, RequestPaymentBalance>> GetPaymentBalancesAsync(List<Guid> ids, Guid excluded, CancellationToken ct) => db.RequestAmounts.AsNoTracking().Where(r => ids.Contains(r.Id)).Select(r => new RequestPaymentBalance(r.Id, r.AcceptedAmount, r.RequestAmountPayments.Where(p => p.PaymentId != excluded).Sum(p => p.Amount))).ToDictionaryAsync(r => r.Id, ct);
    public void Add(RequestAmount item) => db.RequestAmounts.Add(item);
    public void Apply(RequestAmount current, RequestAmount input)
    {
        db.Entry(current).CurrentValues.SetValues(input);
        current.RequestAmountSupplyFactor = input.RequestAmountSupplyFactor;
        current.RequestAmountOrderHeads = input.RequestAmountOrderHeads;
    }

    public void AddCredit(Accountancy item) => db.Accountancies.Add(item);
    public void RemoveCredit(Accountancy item) => db.Accountancies.Remove(item);
    public void AddPayment(Payment item) => db.Payments.Add(item);

    public void ApplyPayment(Payment current, Payment input)
    {
        // Update only the existing tracked payment and its existing junction rows.
        // Validation has already loaded RequestAmountPayments into this DbContext.
        var amounts = input.RequestAmountPayments.ToDictionary(x => x.RequestAmountId, x => x.Amount);
        var links = current.RequestAmountPayments;
        if (current.Id != input.Id || links.Count != amounts.Count || links.Any(x => !amounts.ContainsKey(x.RequestAmountId)))
            throw new InvalidOperationException("درخواست‌های مرتبط با پرداخت قابل تغییر نیستند.");

        input.PaymentNumber = current.PaymentNumber;
        input.CreateDate = current.CreateDate;
        input.CreateDateTxt = current.CreateDateTxt;
        input.UserCreatorID = current.UserCreatorID;
        input.UserCreator = current.UserCreator;
        input.IsDeleted = current.IsDeleted;

        db.Entry(current).CurrentValues.SetValues(input);
        foreach (var link in links)
        {
            var amount = amounts[link.RequestAmountId];
            if (link.Amount == amount) continue;
            link.Amount = amount;
            link.ModifyDate = input.ModifyDate;
            link.ModifyDateTxt = input.ModifyDateTxt;
        }
    }

    public void SaveAttachments(IList<Attachment> attachments) => db.Attachments.UpdateRange(attachments);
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

    private IQueryable<SupplierFinancialSummaryVModel> GetSupplierFinancialSummaries(Guid[]? supplierIds = null)
    {
        var supplies = db.SupplyFactors.AsNoTracking().AsQueryable();
        if (supplierIds != null) supplies = supplies.Where(x => supplierIds.Contains(x.SupplierId));
        var supplyAmounts = supplies.GroupBy(x => x.SupplierId).Select(g => new { SupplierId = g.Key, SupplyAmount = g.Sum(x => x.PaymentAmount), PaidAmount = 0m });
        var paymentRows = db.RequestAmountPayments.AsNoTracking().AsQueryable();
        if (supplierIds != null)
            paymentRows = paymentRows.Where(x => x.RequestAmount.TargetPersonId.HasValue && supplierIds.Contains(x.RequestAmount.TargetPersonId.Value));
        var paidAmounts = paymentRows
            .Where(x => x.RequestAmount.TargetPersonId.HasValue
                && x.RequestAmount.RequestAmountType != RequestAmountTypeEnum.تنخواه
                && x.RequestAmount.RequestAmountType != RequestAmountTypeEnum.عودت_به_مشتری)
            .GroupBy(x => x.RequestAmount.TargetPersonId!.Value)
            .Select(g => new { SupplierId = g.Key, SupplyAmount = 0m, PaidAmount = g.Sum(x => x.Amount) });
        return supplyAmounts.Concat(paidAmounts).GroupBy(x => x.SupplierId).Select(g => new SupplierFinancialSummaryVModel { SupplierId = g.Key, TotalSupplyAmount = g.Sum(x => x.SupplyAmount), TotalPaidAmount = g.Sum(x => x.PaidAmount), SupplierDebt = g.Sum(x => x.SupplyAmount) - g.Sum(x => x.PaidAmount) });
    }

    // Historical requests may have stored only the user's name. Resolve the
    // current cashier title once per result set without modifying stored records.
    private async Task PopulateCashierTargetTextsAsync(IEnumerable<RequestAmount> requests, CancellationToken ct)
    {
        var cashRequests = requests.Where(x => x.RequestAmountType == RequestAmountTypeEnum.تنخواه && x.TargetPersonId.HasValue).ToList();
        if (cashRequests.Count == 0) return;

        var ids = cashRequests.Select(x => x.TargetPersonId!.Value).Distinct().ToList();
        var names = await (await access.ApplyAsync(db.Cashiers.AsNoTracking(), "View", ct))
            .Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, Text = c.UserTxt + " - " + c.Title })
            .ToDictionaryAsync(c => c.Id, c => c.Text, ct);

        foreach (var request in cashRequests)
            if (names.TryGetValue(request.TargetPersonId!.Value, out var name))
                request.TargetPersonTxt = name;
    }

    public async Task<RequestAmountList> GetListAsync(int type, string? search, int searchNumber, Guid? orderHeadId, string userId, bool readAll, CancellationToken ct, RequestAmountTypeEnum? kind = null, int? page = null, QueryFilter? filter = null)
    {
        var baseQuery = await VisibleRequestsAsync(db.RequestAmounts.OrderByDescending(f => f.CreateDate).AsNoTracking(), ct);
        var visibleOrders = await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct);
        if (orderHeadId.HasValue)
        {
            var related = await access.ApplyPreFactorRelatedViewAsync(db.OrderHeads.AsNoTracking()
                .Where(h => h.Id == orderHeadId.Value && !h.IsDeleted), ct);
            visibleOrders = visibleOrders.Union(related);
        }
        var visibleSupplyFactors = await access.ApplyAsync(db.SupplyFactors.AsNoTracking(), "View", ct);
        if (!access.IsEnforced("RequestAmount") && !readAll)
        {
            baseQuery = baseQuery.Where(f => f.UserCreatorID == userId);
        }

        if (orderHeadId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.RequestAmountOrderHeads.Any(ra => ra.OrderHeadId == orderHeadId.Value));
        }

        if (!string.IsNullOrEmpty(search))
        {
            var visibleCashiers = await access.ApplyAsync(db.Cashiers.AsNoTracking(), "View", ct);
            baseQuery = baseQuery.Where(f => f.RequestNumber == searchNumber || f.Description.Contains(search) || f.TargetPersonTxt.Contains(search) || (f.RequestAmountType == RequestAmountTypeEnum.تنخواه && visibleCashiers.Any(c => c.Id == f.TargetPersonId && (c.UserTxt + " - " + c.Title).Contains(search))) || f.UserCreator.Contains(search) || f.RequestAmountSupplyFactor.Any(raSf => visibleSupplyFactors.Any(sf => sf.Id == raSf.SupplyFactorId && sf.SerialNumber == search)) || f.RequestAmountOrderHeads.Any(raOh => visibleOrders.Any(oh => oh.Id == raOh.OrderHeadId && oh.OrderNumber.ToString() == search)));
        }

        if (kind.HasValue) baseQuery = baseQuery.Where(row => row.RequestAmountType == kind.Value);
        if (filter?.HasFilter == true)
            baseQuery = baseQuery.ApplyFilter(filter, row => row.TargetPersonId, row => row.CreateDate, row => row.UserCreatorID);
        var statusCounts = await baseQuery.GroupBy(row => row.RequestStatus)
            .Select(group => new { Status = group.Key, Count = group.Count() }).ToListAsync(ct);
        var filterCounts = new Dictionary<int, int>
        {
            [-1] = statusCounts.Sum(row => row.Count),
            [1] = statusCounts.Where(row => row.Status is RequestStatusEnum.در_انتظار_تایید_مدیرعامل or RequestStatusEnum.در_انتظار_ارسال_به_مالی).Sum(row => row.Count),
            [2] = statusCounts.Where(row => row.Status == RequestStatusEnum.در_انتظار_پرداخت).Sum(row => row.Count),
            [3] = statusCounts.Where(row => row.Status == RequestStatusEnum.پرداخت_شده).Sum(row => row.Count),
        };
        var query = type switch
        {
            1 => baseQuery.Where(f => f.RequestStatus == RequestStatusEnum.در_انتظار_تایید_مدیرعامل || f.RequestStatus == RequestStatusEnum.در_انتظار_ارسال_به_مالی),
            2 => baseQuery.Where(f => f.RequestStatus == RequestStatusEnum.در_انتظار_پرداخت),
            3 => baseQuery.Where(f => f.RequestStatus == RequestStatusEnum.پرداخت_شده),
            _ => baseQuery
        };
        var totalCount = filterCounts.GetValueOrDefault(type, filterCounts[-1]);
        var pageSize = page.HasValue ? RequestAmountList.WorkQueuePageSize : 0;
        var currentPage = page.HasValue
            ? Math.Clamp(page.Value, 1, Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize))) : 1;
        query = query.OrderByDescending(row => row.CreateDate).ThenByDescending(row => row.Id);
        if (page.HasValue)
        {
            query = query.Skip((currentPage - 1) * pageSize).Take(pageSize);
            // Fetch only page rows and scalar totals, then load the two independent
            // child collections in bounded batches. No sibling collection cross product.
            var pageData = await query.Select(ra => new RequestAmountRow
            {
                RequestAmount = ra,
                TotalPaymentAmount = ra.RequestAmountPayments.Sum(link => link.Amount)
            }).ToListAsync(ct);
            if (pageData.Count == 0)
                return new(pageData, filterCounts) { Page = currentPage, PageSize = pageSize, TotalCount = totalCount };

            var ids = pageData.Select(row => row.RequestAmount.Id).ToArray();
            var supplyLinks = await db.RequestAmountSupplyFactors.AsNoTracking()
                .Where(link => ids.Contains(link.RequestAmountId) &&
                    visibleSupplyFactors.Any(sf => sf.Id == link.SupplyFactorId))
                .Select(link => new { link.RequestAmountId, link.SupplyFactor.SerialNumber }).ToListAsync(ct);
            var orderLinks = await db.RequestAmountOrderHeads.AsNoTracking()
                .Where(link => ids.Contains(link.RequestAmountId) &&
                    visibleOrders.Any(order => order.Id == link.OrderHeadId))
                .Select(link => new { link.RequestAmountId, link.OrderHead.OrderNumber, link.OrderHead.CustomerTxt }).ToListAsync(ct);
            var suppliesByRequest = supplyLinks.ToLookup(link => link.RequestAmountId);
            var ordersByRequest = orderLinks.ToLookup(link => link.RequestAmountId);
            var supplierIds = pageData.Select(row => row.RequestAmount)
                .Where(row => row.TargetPersonId.HasValue && row.RequestAmountType != RequestAmountTypeEnum.تنخواه &&
                    row.RequestAmountType != RequestAmountTypeEnum.عودت_به_مشتری)
                .Select(row => row.TargetPersonId!.Value).Distinct().ToArray();
            Dictionary<Guid, SupplierFinancialSummaryVModel> financials = new();
            if (supplierIds.Length > 0 && await access.HasAsync("SupplyFactor", "View", ct) &&
                await access.HasAsync("Payment", "View", ct) && await access.HasAsync("RequestAmount", "View", ct))
                financials = await GetSupplierFinancialSummaries(supplierIds).ToDictionaryAsync(row => row.SupplierId, ct);

            foreach (var row in pageData)
            {
                var request = row.RequestAmount;
                row.SupplyFactorSerials = suppliesByRequest[request.Id].Select(link => link.SerialNumber).ToList();
                row.OrderHeadSerials = ordersByRequest[request.Id].Select(link => link.OrderNumber).ToList();
                row.CustomerNames = ordersByRequest[request.Id].Select(link => link.CustomerTxt).ToList();
                if (request.RequestAmountType != RequestAmountTypeEnum.تنخواه &&
                    request.RequestAmountType != RequestAmountTypeEnum.عودت_به_مشتری &&
                    request.TargetPersonId is Guid supplierId && financials.TryGetValue(supplierId, out var summary))
                {
                    row.SupplierDebt = summary.SupplierDebt;
                    row.TotalSupplyFactor = summary.TotalSupplyAmount;
                    row.TotalSupplyPayment = summary.TotalPaidAmount;
                }
            }
            await PopulateCashierTargetTextsAsync(pageData.Select(row => row.RequestAmount), ct);
            return new(pageData, filterCounts) { Page = currentPage, PageSize = pageSize, TotalCount = totalCount };
        }
        var supplierFinancials = GetSupplierFinancialSummaries();
        if (!await access.HasAsync("SupplyFactor", "View", ct) ||
            !await access.HasAsync("Payment", "View", ct) ||
            !await access.HasAsync("RequestAmount", "View", ct))
            supplierFinancials = supplierFinancials.Where(x => false);
        var data = await query.GroupJoin(supplierFinancials,
            ra => ra.RequestAmountType == RequestAmountTypeEnum.تنخواه || ra.RequestAmountType == RequestAmountTypeEnum.عودت_به_مشتری ? null : ra.TargetPersonId,
            sf => (Guid?)sf.SupplierId, (ra, financials) => new { RequestAmount = ra, Financial = financials.FirstOrDefault() }).Select(x => new RequestAmountRow { RequestAmount = x.RequestAmount, SupplyFactorSerials = x.RequestAmount.RequestAmountSupplyFactor.Where(l => visibleSupplyFactors.Any(sf => sf.Id == l.SupplyFactorId)).Select(x => x.SupplyFactor.SerialNumber).ToList(), OrderHeadSerials = x.RequestAmount.RequestAmountOrderHeads.Where(l => visibleOrders.Any(h => h.Id == l.OrderHeadId)).Select(x => x.OrderHead.OrderNumber).ToList(), CustomerNames = x.RequestAmount.RequestAmountOrderHeads.Where(l => visibleOrders.Any(h => h.Id == l.OrderHeadId)).Select(x => x.OrderHead.CustomerTxt).ToList(), TotalPaymentAmount = x.RequestAmount.RequestAmountPayments.Sum(x => x.Amount), SupplierDebt = x.Financial != null ? x.Financial.SupplierDebt : 0, TotalSupplyFactor = x.Financial != null ? x.Financial.TotalSupplyAmount : 0, TotalSupplyPayment = x.Financial != null ? x.Financial.TotalPaidAmount : 0, }).ToListAsync(ct);
        await PopulateCashierTargetTextsAsync(data.Select(x => x.RequestAmount), ct);
        return new(data, filterCounts) { Page = currentPage, PageSize = pageSize, TotalCount = totalCount };
    }

    public async Task<RequestAmountRow?> GetDetailsAsync(Guid id, CancellationToken ct)
    {
        var visibleRequests = await VisibleRequestsAsync(db.RequestAmounts.AsNoTracking(), ct);
        var visibleOrders = await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct);
        var visibleSupplyFactors = await access.ApplyAsync(db.SupplyFactors.AsNoTracking(), "View", ct);
        var data = await visibleRequests.Where(f => f.Id == id).Include(f => f.RequestAmountOrderHeads).Include(f => f.RequestAmountSupplyFactor).Select(ra => new RequestAmountRow { RequestAmount = ra, SupplyFactorSerials = ra.RequestAmountSupplyFactor.Join(visibleSupplyFactors, raSf => raSf.SupplyFactorId, sf => sf.Id, (raSf, sf) => sf.SerialNumber).ToList(), OrderHeadSerials = ra.RequestAmountOrderHeads.Join(visibleOrders, raOh => raOh.OrderHeadId, oh => oh.Id, (raOh, oh) => oh.OrderNumber).ToList(), }).FirstOrDefaultAsync(ct);
        if (data != null)
            await PopulateCashierTargetTextsAsync([data.RequestAmount], ct);
        return data;
    }

    public async Task<RequestPaymentsTable> GetPaymentsTableAsync(Guid id, TableRequest table, CancellationToken ct)
    {
        var draw = table.Draw;
        var start = table.Start;
        var length = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var visiblePayments = await access.ApplyAsync(db.Payments.AsNoTracking(), "View", ct);
        var query = visiblePayments.Where(p => p.RequestAmountPayments.Any(x => x.RequestAmountId == id)).Select(p => new RequestPaymentRow { Payment = p, RequestPaymentAmount = p.RequestAmountPayments.Where(x => x.RequestAmountId == id).Select(x => x.Amount).FirstOrDefault() }).OrderByDescending(f => f.Payment.CreateDate).AsNoTracking();
        var recordsTotal = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(sortColumn) && !string.IsNullOrEmpty(sortColumnDirection))
        {
            var isAscending = sortColumnDirection == "asc";
            query = sortColumn switch
            {
                "PaymentNumber" => isAscending ? query.OrderBy(f => f.Payment.PaymentNumber) : query.OrderByDescending(f => f.Payment.PaymentNumber),
                "RequestPaymentAmount" => isAscending ? query.OrderBy(f => f.RequestPaymentAmount) : query.OrderByDescending(f => f.RequestPaymentAmount),
                "CreateDateTxt" => isAscending ? query.OrderBy(f => f.Payment.CreateDate) : query.OrderByDescending(f => f.Payment.CreateDate),
                "PaymentDateTxt" => isAscending ? query.OrderBy(f => f.Payment.PaymentDate) : query.OrderByDescending(f => f.Payment.PaymentDate),
                _ => query
            };
        }

        if (length != -1)
            query = query.Skip(start).Take(length);
        var data = await query.ToListAsync(ct);
        var ids = data.Select(x => x.Payment.Id).ToArray();
        var editable = await access.ApplyAsync(visiblePayments, "Edit", ct);
        var deletable = await access.ApplyAsync(visiblePayments, "Delete", ct);
        var editableIds = (await editable.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        var deletableIds = (await deletable.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        var payableRequests = await access.ApplyAsync(await VisibleRequestsAsync(db.RequestAmounts.AsNoTracking(), ct), "Pay", ct);
        var blockedIds = (await db.RequestAmountPayments.AsNoTracking()
            .Where(link => ids.Contains(link.PaymentId) && !payableRequests.Any(r => r.Id == link.RequestAmountId))
            .Select(link => link.PaymentId).Distinct().ToListAsync(ct)).ToHashSet();
        foreach (var row in data)
        {
            row.CanEdit = editableIds.Contains(row.Payment.Id) && !blockedIds.Contains(row.Payment.Id);
            row.CanDelete = deletableIds.Contains(row.Payment.Id) && !blockedIds.Contains(row.Payment.Id);
        }
        return new(draw, recordsTotal, recordsTotal, data);
    }

    public async Task<RequestAmountsTable> GetTableAsync(TableRequest table, int searchNumber, CancellationToken ct)
    {
        var draw = table.Draw;
        var start = table.Start;
        var length = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var searchValue = table.Search;
        var query = await VisibleRequestsAsync(db.RequestAmounts.OrderByDescending(f => f.CreateDate).AsNoTracking(), ct);
        if (!string.IsNullOrEmpty(searchValue))
        {
            query = query.Where(f => f.Amount == searchNumber);
        }

        var recordsTotal = await query.CountAsync(ct);
        if (!string.IsNullOrEmpty(sortColumn) && !string.IsNullOrEmpty(sortColumnDirection))
        {
            var isAscending = sortColumnDirection == "asc";
            query = sortColumn switch
            {
                "Amount" => isAscending ? query.OrderBy(f => f.Amount) : query.OrderByDescending(f => f.Amount),
                "AcceptedAmount" => isAscending ? query.OrderBy(f => f.AcceptedAmount) : query.OrderByDescending(f => f.AcceptedAmount),
                "DocType" => isAscending ? query.OrderBy(f => f.DocType) : query.OrderByDescending(f => f.DocType),
                _ => query
            };
        }

        if (length != -1)
            query = query.Skip(start).Take(length);
        var data = await query.ToListAsync(ct);
        return new(draw, recordsTotal, recordsTotal, data);
    }
}
