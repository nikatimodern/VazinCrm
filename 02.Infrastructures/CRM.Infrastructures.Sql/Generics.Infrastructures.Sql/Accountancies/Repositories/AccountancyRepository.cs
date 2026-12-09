#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Rules;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Querying;
using CRM.Core.Domain.Accountancies.Repositories;
using CRM.Core.Domain.PreFactors.Enum;
using CRM.Infrastructures.Sql.Accountancies.QueryExtensions;
using CRM.Infrastructures.Sql.Querying;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.Accountancies.Repositories;
public sealed class AccountancyRepository(CRMContextDb db, CRM.Core.Domain.AccessCatalog.Repositories.IDocumentReadAccess access) : IAccountancyRepository
{
    public Task<Accountancy?> GetAsync(Guid id, bool parent, bool tracking, CancellationToken ct) => (tracking ? db.Accountancies : db.Accountancies.AsNoTracking()).Include(a => a.AccountancyTransfer).Where(a => a.InvoiceType != InvoiceTypeEnum.تنخواه).FirstOrDefaultAsync(a => parent ? a.ParentId == id : a.Id == id, ct);
    public async Task<List<Attachment>> GetAttachmentsAsync(Guid id, CancellationToken ct) =>
        await (await access.ApplyAsync(db.Attachments.AsNoTracking().Where(a => a.EntityId == id && !a.IsDeleted), "View", ct)).ToListAsync(ct);
    public Task<PreFactor?> GetPreFactorAsync(Guid? id, CancellationToken ct) => db.PreFactors.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
    public async Task<List<Accountancy>> GetWalletAsync(Guid customerId, CancellationToken ct) => await (await access.ApplyAsync(db.Accountancies.AsNoTracking(), "View", ct)).ForCustomer(customerId).NotVosoled().Where(a => a.Wallet && a.AccType == AcEnum.واریزی).ToListAsync(ct);
    public async Task<List<BankAccount>> GetBankAccountsAsync(BankAccountTypeEnum? type, CancellationToken ct) => await (await access.ApplyAsync(db.BankAccounts.AsNoTracking(), "View", ct)).Where(b => b.Active && (!type.HasValue || b.BankAccountType == type)).OrderBy(b => b.AccountName).ToListAsync(ct);
    public Task<BankAccount?> GetBankAsync(Guid id, bool tracking, CancellationToken ct) => (tracking ? db.BankAccounts : db.BankAccounts.AsNoTracking()).FirstOrDefaultAsync(b => b.Id == id, ct);
    public Task<List<Accountancy>> GetPendingAsync(Guid pfId, CancellationToken ct) => db.Accountancies.ForPreFactor(pfId).Where(a => a.Status == AccStatusEnum.ثبت_اولیه || a.Status == AccStatusEnum.رد_شده).ToListAsync(ct);
    public Task<AccountancyTransfer?> GetTransferAsync(Guid accountancyId, CancellationToken ct) => db.AccountancyTransfers.AsNoTracking().FirstOrDefaultAsync(x => x.AccountancyId == accountancyId, ct);
    public async Task SaveTransferAsync(AccountancyTransfer transfer, CancellationToken ct)
    {
        var existing = await db.AccountancyTransfers.FirstOrDefaultAsync(x => x.AccountancyId == transfer.AccountancyId, ct);
        if (existing == null)
            db.AccountancyTransfers.Add(transfer);
        else
        {
            existing.CustomerId = transfer.CustomerId;
            existing.Beneficiary = transfer.Beneficiary;
            existing.ToName = transfer.ToName;
            existing.ModifyDate = DateTime.Now;
            existing.ModifyDateTxt = transfer.ModifyDateTxt;
        }
        await db.SaveChangesAsync(ct);
    }
    public async Task<bool> RemoveTransferAsync(Guid accountancyId, CancellationToken ct)
    {
        var transfer = await db.AccountancyTransfers.FirstOrDefaultAsync(x => x.AccountancyId == accountancyId, ct);
        if (transfer == null)
            return false;
        db.AccountancyTransfers.Remove(transfer);
        await db.SaveChangesAsync(ct);
        return true;
    }
    public async Task<bool> RemoveVosolAsync(Guid accountancyId, CancellationToken ct, DepositOriginalCheque? original = null)
    {
        var accountancy = await db.Accountancies.FirstOrDefaultAsync(x => x.Id == accountancyId && x.InvoiceType != InvoiceTypeEnum.تنخواه, ct);
        if (accountancy == null)
            return false;
        accountancy.Vosoled = false;
        if (original != null)
        {
            accountancy.credit = original.Amount;
            accountancy.VosolDateM = original.Due.Date;
            accountancy.VosolDate = CRM.Framework.BaseServices.GetDatePersian(original.Due);
        }
        await db.SaveChangesAsync(ct);
        return true;
    }
    public void SaveBank(BankAccount item, bool create)
    {
        if (create)
            db.BankAccounts.Add(item);
        else
            db.BankAccounts.Update(item);
    }

    public async Task RemoveTasksAsync(Guid id, CancellationToken ct)
    {
        var tasks = await db.Carizos.Where(t => t.EntityId == id).ToListAsync(ct);
        db.Carizos.RemoveRange(tasks);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
    public async Task<InvoiceTotals?> GetTotalsAsync(int type, Guid? id, CancellationToken ct)
    {
        var preFactors = db.PreFactors.AsNoTracking();
        var acc = db.Accountancies.AsNoTracking();
        decimal discount, total, tax;
        if (type is 1 or 11 or 12)
        {
            var pf = await GetPreFactorAsync(id, ct);
            if (pf == null)
                return null;
            var sums = await acc.ForPreFactor(pf.Id).Where(row => !row.IsDeleted)
                .Select(PreFactorPaymentRules.Contribution).GroupBy(_ => 1)
                .Select(g => new { Received = g.Sum(row => row.IsReturn ? 0m : row.Amount),
                    Returned = g.Sum(row => row.IsReturn ? row.Amount : 0m) })
                .FirstOrDefaultAsync(ct);
            return new InvoiceTotals(pf.Discount, pf.SumTotalAmount, pf.TotalTax, sums?.Received ?? 0m, sums?.Returned ?? 0m)
                { FinalAmount = pf.PaymentAmount };
        }
        else if (type == 2)
        {
            var factor = await db.Factors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);
            if (factor == null)
                return null;
            discount = factor.Discount;
            total = factor.SumTotalAmount;
            tax = factor.TotalTax;
            acc = acc.Where(a => a.fid == id && a.InvoiceType == InvoiceTypeEnum.فاکتور && a.AccType == AcEnum.واریزی);
        }
        else if (type is 3 or 4 or 5)
        {
            preFactors = type == 3 ? preFactors.Where(p => p.DealId == id) : preFactors.Where(p => p.CustomerId == id);
            var sums = await preFactors.GroupBy(p => 1).Select(g => new { Discount = g.Sum(p => p.Discount), Total = g.Sum(p => p.SumTotalAmount), Tax = g.Sum(p => p.TotalTax) }).FirstOrDefaultAsync(ct);
            discount = sums?.Discount ?? 0;
            total = sums?.Total ?? 0;
            tax = sums?.Tax ?? 0;
            acc = (type == 3 ? acc.Where(a => a.DealId == id) : acc.Where(a => a.CustomerId == id)).Where(a => a.InvoiceType == InvoiceTypeEnum.پیش_فاکتور && ((a.PayType != PayTypeEnum.اعتباری && a.PayType != PayTypeEnum.چکی) || ((a.PayType == PayTypeEnum.اعتباری || a.PayType == PayTypeEnum.چکی) && !a.Vosoled)));
        }
        else
            return null;
        var received = await acc.Where(a => a.AccType == AcEnum.واریزی).SumAsync(a => a.credit, ct) ?? 0;
        var returned = type == 2 ? 0 : await acc.Where(a => a.AccType == AcEnum.برگشتی).SumAsync(a => a.BackWard, ct) ?? 0;
        return new(discount, total, tax, received, returned);
    }

    public async Task<AccountancyPayments> GetPaymentsAsync(int type, Guid id, bool depositsOnly, bool realizedDepositsOnly, bool returnsOnly, CancellationToken ct)
    {
        var source = db.Accountancies.AsNoTracking().Include(a => a.Deal).Include(a => a.AccountancyTransfer);
        var query = type == 1
            ? await access.ApplyPreFactorRelatedViewAsync(source.ForPreFactor(id), ct)
            : await access.ApplyAsync(source, "View", ct);
        PreFactor? pf = null;
        Deal? deal = null;
        switch (type)
        {
            case 1:
                pf = await (await access.PreFactorsAsync(db.PreFactors.AsNoTracking().Where(p => p.Id == id && !p.IsDeleted), "View", ct)).FirstOrDefaultAsync(ct);
                if (pf == null) return new([], null, null);
                break;
            case 2:
                query = query.ForFactor(id);
                break;
            case 3:
                query = realizedDepositsOnly
                    ? query.ForPreFactor().Where(payment => db.PreFactors.Any(preFactor =>
                        preFactor.DealId == id && preFactor.Id == payment.pfid))
                    : query.ForDeal(id);
                deal = await db.Deals.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
                break;
            case 4:
                query = query.ForCustomer(id).Where(a => a.Wallet);
                break;
            case 5:
                query = realizedDepositsOnly ? query.Where(payment => payment.CustomerId == id) : query.ForCustomer(id);
                break;
        }

        if (depositsOnly)
        {
            if (!realizedDepositsOnly || type != 5)
                query = query.Where(a => a.InvoiceType == InvoiceTypeEnum.پیش_فاکتور);
            query = query.Where(a => a.AccType == (returnsOnly ? AcEnum.برگشتی : AcEnum.واریزی));
            if (realizedDepositsOnly)
            {
                query = query.Where(a => a.Status == AccStatusEnum.تایید_شده);
                if (!returnsOnly)
                    query = query.Where(a => a.PayType == PayTypeEnum.نقدی
                        || (a.PayType == PayTypeEnum.چکی && a.Vosoled));
            }
        }

        return new(await query.ToListAsync(ct), pf, deal);
    }

    public async Task<AccountancyCartable> GetCartableAsync(string? serVal, int searchNumber, int type, PayTypeEnum? payType, CancellationToken ct, AcEnum? accType = null, int? page = null, QueryFilter? filter = null, bool exportExcel = false, bool receivedChecksOnly = false)
    {
        var baseQuery = await access.ApplyAsync(db.Accountancies.AsNoTracking().Include(x => x.Deal).Include(x => x.AccountancyTransfer).ForPreFactor().OrderByDescending(x => x.CreateDate), "View", ct);
        // Listing is governed by View; approval permissions apply to individual actions.
        if (receivedChecksOnly)
            baseQuery = await access.ReceivedChecksAsync(baseQuery.Where(row => row.PayType == PayTypeEnum.چکی), ct);

        if (accType.HasValue)
            baseQuery = baseQuery.Where(f => f.AccType == accType.Value);
        if (payType.HasValue)
        {
            baseQuery = baseQuery.Where(f => f.PayType == payType.Value);
        }

        if (!string.IsNullOrWhiteSpace(serVal))
        {
            var serNum = searchNumber;
            baseQuery = baseQuery.Where(f => f.pfSerialNumber == serNum || f.SerialNum == serNum || f.UserCreator.Contains(serVal) || f.CustomerName.Contains(serVal));
        }

        if (filter?.HasFilter == true)
            baseQuery = baseQuery.ApplyFilter(filter, row => row.CustomerId, row => row.VosolDateM, row => row.UserCreatorID);
        if (exportExcel)
            baseQuery = await access.ApplyAsync(baseQuery, "ExportExcel", ct);

        // All counters use a single grouped SQL read over the same authorized filter.
        var statusCounts = await baseQuery.GroupBy(row => row.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() }).ToListAsync(ct);
        var filterCounts = new Dictionary<int, int>
        {
            [-1] = statusCounts.Sum(row => row.Count),
            [1] = statusCounts.Where(row => row.Status is AccStatusEnum.در_دست_تایید or AccStatusEnum.ثبت_اولیه).Sum(row => row.Count),
            [2] = statusCounts.Where(row => row.Status == AccStatusEnum.تایید_شده).Sum(row => row.Count),
            [3] = statusCounts.Where(row => row.Status == AccStatusEnum.رد_شده).Sum(row => row.Count),
        };
        var query = type switch
        {
            1 => baseQuery.Where(f => f.Status == AccStatusEnum.در_دست_تایید || f.Status == AccStatusEnum.ثبت_اولیه),
            2 => baseQuery.Where(f => f.Status == AccStatusEnum.تایید_شده),
            3 => baseQuery.Where(f => f.Status == AccStatusEnum.رد_شده),
            _ => baseQuery
        };
        // Count and page the same View-scoped, filtered records. Stable ordering
        // avoids gaps/duplicates for records with equal creation timestamps.
        var totalCount = filterCounts.GetValueOrDefault(type, filterCounts[-1]);
        if (exportExcel)
            return new(await query.OrderByDescending(row => row.CreateDate).ThenByDescending(row => row.Id).ToListAsync(ct), filterCounts) { TotalCount = totalCount };
        if (page.HasValue)
        {
            const int pageSize = AccountancyCartable.WorkQueuePageSize;
            var lastPage = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            var currentPage = Math.Clamp(page.Value, 1, lastPage);
            var items = await query.OrderByDescending(row => row.CreateDate).ThenByDescending(row => row.Id)
                .Skip((currentPage - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return new(items, filterCounts) { Page = currentPage, PageSize = pageSize, TotalCount = totalCount };
        }
        // Keep the legacy endpoint's contract until its final retirement.
        if (string.IsNullOrWhiteSpace(serVal))
            query = query.Take(100);
        var accS = await query.ToListAsync(ct);
        return new(accS, filterCounts) { TotalCount = totalCount };
    }

    public async Task<AccountancyTable> GetTableAsync(TableRequest table, QueryFilter filter, int accType, int payType, string userId, bool readAll, CancellationToken ct)
    {
        var draw = table.Draw;
        var skip = table.Start;
        var pageSize = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var searchValue = table.Search;
        var recordsTotal = 0;
        var dataF = await access.ApplyAsync(db.Accountancies.AsNoTracking().Where(f => f.FirstAcc == false && f.InvoiceType != InvoiceTypeEnum.تنخواه), "View", ct);
        if (!access.IsEnforced("Accountancy") && !readAll)
        {
            dataF = dataF.Where(f => f.UserCreatorID == userId);
        }

        if (filter.HasFilter)
        {
            dataF = dataF.ApplyFilter(filter, f => f.CustomerId, f => f.VosolDateM, f => f.UserCreatorID);
        }

        dataF = accType switch
        {
            1 => dataF.Where(f => f.AccType == AcEnum.واریزی).AsQueryable(),
            2 => dataF.Where(f => f.AccType == AcEnum.بدهکاری).AsQueryable(),
            3 => dataF.Where(f => f.AccType == AcEnum.برگشتی).AsQueryable(),
            _ => dataF
        };
        dataF = payType switch
        {
            1 => dataF.Where(f => f.PayType == PayTypeEnum.نقدی).AsQueryable(),
            2 => dataF.Where(f => f.PayType == PayTypeEnum.چکی).AsQueryable(),
            3 => dataF.Where(f => f.PayType == PayTypeEnum.اعتباری).AsQueryable(),
            4 => dataF.Where(f => f.PayType == PayTypeEnum.تهاتری).AsQueryable(),
            _ => dataF
        };
        if (!string.IsNullOrEmpty(searchValue))
        {
            dataF = dataF.Where(m => m.SerialNum.ToString() == searchValue || m.CustomerName.Contains(searchValue) || m.CustomerCode.ToString() == searchValue || m.BankAccountTxt.Contains(searchValue) || m.Beneficiary.Contains(searchValue) || m.ToName.Contains(searchValue) || m.credit.ToString() == searchValue || m.pfSerialNumber.ToString() == searchValue).AsQueryable();
        }

        if (!(string.IsNullOrEmpty(sortColumn) && string.IsNullOrEmpty(sortColumnDirection)))
        {
            if (sortColumnDirection == "asc")
            {
                dataF = sortColumn switch
                {
                    "UserCreator" => dataF.OrderBy(f => f.UserCreator),
                    "PfSerialNumber" => dataF.OrderBy(f => f.pfSerialNumber),
                    "BankAccountTxt" => dataF.OrderBy(f => string.IsNullOrEmpty(f.BankAccountTxt)).ThenBy(f => f.BankAccountTxt),
                    "Customer" => dataF.OrderBy(f => f.CustomerCode),
                    "VosolDate" => dataF.OrderBy(f => f.VosolDateM == null).ThenBy(f => f.VosolDateM),
                    "credit" => dataF.OrderBy(f => f.credit == null).ThenBy(f => f.credit),
                    _ => dataF.OrderBy(f => f.SerialNum)};
            }
            else
            {
                dataF = sortColumn switch
                {
                    "UserCreator" => dataF.OrderByDescending(f => f.UserCreator),
                    "PfSerialNumber" => dataF.OrderByDescending(f => f.pfSerialNumber),
                    "BankAccountTxt" => dataF.OrderBy(f => string.IsNullOrEmpty(f.BankAccountTxt)).ThenByDescending(f => f.BankAccountTxt),
                    "Customer" => dataF.OrderByDescending(f => f.CustomerCode),
                    "VosolDate" => dataF.OrderBy(f => f.VosolDateM == null).ThenByDescending(f => f.VosolDateM),
                    "credit" => dataF.OrderBy(f => f.credit == null).ThenByDescending(f => f.credit),
                    _ => dataF.OrderByDescending(f => f.SerialNum)};
            }
        }

        recordsTotal = await dataF.CountAsync(ct);
        List<Accountancy> data;
        if (pageSize == -1)
            data = await dataF.Skip(skip).ToListAsync(ct);
        else
            data = await dataF.Skip(skip).Take(pageSize).ToListAsync(ct);
        return new(draw, recordsTotal, recordsTotal, data);
    }

    public async Task<BankAccountTable> GetBankTableAsync(TableRequest table, int? type, CancellationToken ct)
    {
        var draw = table.Draw;
        var skip = table.Start;
        var pageSize = table.Length;
        var sortColumn = table.SortColumn;
        var sortColumnDirection = table.SortDirection;
        var searchValue = table.Search?.Trim();
        var dataF = await access.ApplyAsync(db.BankAccounts.AsNoTracking(), "View", ct);
        var recordsTotal = await dataF.CountAsync(ct);
        if (!string.IsNullOrWhiteSpace(searchValue))
        {
            var text = searchValue.Replace('ي', 'ی').Replace('ك', 'ک');
            var number = string.Concat(text.Select(c => c >= '۰' && c <= '۹' ? (char)('0' + c - '۰')
                : c >= '٠' && c <= '٩' ? (char)('0' + c - '٠') : c))
                .Replace(" ", "").Replace("-", "").ToUpperInvariant();
            dataF = dataF.Where(m =>
                (m.AccountName ?? "").Replace("ي", "ی").Replace("ك", "ک").Contains(text) ||
                (m.BankName ?? "").Replace("ي", "ی").Replace("ك", "ک").Contains(text) ||
                (m.BankAccountTypeTxt ?? "").Replace("ي", "ی").Replace("ك", "ک").Contains(text) ||
                (number.Length > 0 && (
                    (m.CartNumber ?? "").Replace(" ", "").Replace("-", "").Contains(number) ||
                    (m.AccountNumber ?? "").Replace(" ", "").Replace("-", "").Contains(number) ||
                    (m.ShebaNumber ?? "").Replace(" ", "").Replace("-", "").ToUpper().Contains(number))) ||
                (text == "رسمی" && m.OfficialType == 1) ||
                ((text == "غیر رسمی" || text == "غیررسمی") && m.OfficialType != 1));
        }

        if (type.HasValue && type != -1)
        {
            dataF = dataF.Where(f => f.BankAccountType == (BankAccountTypeEnum)type);
        }

        // Counts must be computed before Skip/Take for DataTables server-side paging.
        var recordsFiltered = await dataF.CountAsync(ct);
        var ordered = (sortColumn, sortColumnDirection) switch
        {
            ("AccountName", "desc") => dataF.OrderByDescending(f => f.AccountName),
            ("AccountName", _) => dataF.OrderBy(f => f.AccountName),
            (_, "desc") => dataF.OrderByDescending(f => f.CreateDate),
            _ => dataF.OrderBy(f => f.CreateDate)
        };
        var page = ordered.ThenBy(f => f.Id).Skip(Math.Max(0, skip));
        if (pageSize != -1)
            page = page.Take(Math.Max(1, pageSize));
        var data = await page.ToListAsync(ct);
        return new(draw, recordsFiltered, recordsTotal, data);
    }
}
