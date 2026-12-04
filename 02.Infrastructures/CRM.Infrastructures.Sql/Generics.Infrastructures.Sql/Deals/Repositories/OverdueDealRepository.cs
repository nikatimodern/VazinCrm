#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Deals;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.Deals.Repositories;
using CRM.Core.Domain.Querying;
using CRM.Infrastructures.Sql.Querying;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.Deals.Repositories;
public sealed class OverdueDealRepository(CRMContextDb db, IDocumentAccess access) : IOverdueDealRepository
{
    private async Task<IQueryable<Deal>> VisibleOverdueDealsAsync(DateTime cutoff, CancellationToken ct) =>
        (await access.ApplyAsync(db.Deals.AsNoTracking(), "ViewOverdue", ct)).Where(deal =>
            deal.Status == DealStatusEnum.باز && deal.CreateDate >= OverdueDealRules.StartDate && deal.CreateDate <= cutoff);

    public async Task<bool> HasOtherCreatorsAsync(string userId, DateTime cutoff, CancellationToken ct) =>
        await (await VisibleOverdueDealsAsync(cutoff, ct)).AnyAsync(deal =>
            deal.UserCreatorID != null && deal.UserCreatorID != "" && deal.UserCreatorID != userId, ct);

    public async Task<OverdueDealsResult> GetListAsync(QueryFilter filter, OverdueSearch options, CancellationToken ct)
    {
        var now = options.Now;
        var overdueBefore = options.Cutoff;
        var startDate = options.StartDate;
        var endDate = options.EndDate;
        var sortBy = options.SortBy;
        var sortDirection = options.SortDirection;
        var withFollowUp = options.WithFollowUp;
        var query = await VisibleOverdueDealsAsync(overdueBefore, ct);
        var overdueCount = await query.CountAsync(deal => !deal.OverdueFollowUpAt.HasValue || deal.OverdueFollowUpAt <= now, ct);
        query = withFollowUp ? query.Where(deal => deal.OverdueFollowUpAt.HasValue && deal.OverdueFollowUpAt > now) : query.Where(deal => !deal.OverdueFollowUpAt.HasValue || deal.OverdueFollowUpAt <= now);
        if (filter.HasFilter)
        {
            query = query.ApplyFilter(filter, deal => deal.CustomerId, deal => deal.CreateDate, deal => deal.UserCreatorID);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(deal => deal.SerialNumber.ToString() == search || deal.CustomerCode.ToString() == search || deal.Title.Contains(search) || deal.CustomerName.Contains(search) || deal.CusCompanyName.Contains(search) || deal.CommentText.Contains(search));
        }

        // بازه انتخابی مربوط به زمان معوق‌شدن سفارش است (۱۴ روز پس از ثبت).
        if (startDate.HasValue)
        {
            query = query.Where(deal => deal.CreateDate >= startDate.Value.Date.AddDays(-OverdueDealRules.OverdueAfterDays));
        }

        if (endDate.HasValue)
        {
            query = query.Where(deal => deal.CreateDate < endDate.Value.Date.AddDays(1).AddDays(-OverdueDealRules.OverdueAfterDays));
        }

        var descending = !string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        query = (sortBy?.Trim().ToLowerInvariant(), descending) switch
        {
            ("serialnumber", true) => query.OrderByDescending(deal => deal.SerialNumber),
            ("serialnumber", false) => query.OrderBy(deal => deal.SerialNumber),
            ("title", true) => query.OrderByDescending(deal => (deal.Title ?? "").Trim()),
            ("title", false) => query.OrderBy(deal => (deal.Title ?? "").Trim()),
            ("customer", true) => query.OrderByDescending(deal => ((deal.CusCompanyName ?? deal.CustomerName) ?? "").Trim()),
            ("customer", false) => query.OrderBy(deal => ((deal.CusCompanyName ?? deal.CustomerName) ?? "").Trim()),
            ("customercode", true) => query.OrderByDescending(deal => deal.CustomerCode),
            ("customercode", false) => query.OrderBy(deal => deal.CustomerCode),
            ("createdate", true) => query.OrderByDescending(deal => deal.CreateDate),
            ("createdate", false) => query.OrderBy(deal => deal.CreateDate),
            ("waitingdays", true) => query.OrderBy(deal => deal.CreateDate),
            ("waitingdays", false) => query.OrderByDescending(deal => deal.CreateDate),
            ("usercreator", true) => query.OrderByDescending(deal => (deal.UserCreator ?? "").Trim()),
            ("usercreator", false) => query.OrderBy(deal => (deal.UserCreator ?? "").Trim()),
            ("commenttext", true) => query.OrderByDescending(deal => (deal.CommentText ?? "").Trim()),
            ("commenttext", false) => query.OrderBy(deal => (deal.CommentText ?? "").Trim()),
            _ => query.OrderByDescending(deal => deal.CreateDate)};
        var followUp = await access.ApplyAsync(db.Deals.AsNoTracking(), "ManageFollowUp", ct);
        var changeStatus = await access.ApplyAsync(db.Deals.AsNoTracking(), "ChangeStatus", ct);
        var deals = await query.Select(deal => new OverdueDealRow
        {
            Id = deal.Id, SerialNumber = deal.SerialNumber, Title = deal.Title, CustomerName = deal.CustomerName,
            CusCompanyName = deal.CusCompanyName, CustomerCode = deal.CustomerCode, CreateDate = deal.CreateDate,
            OverdueFollowUpAt = deal.OverdueFollowUpAt, UserCreator = deal.UserCreator, UserCreatorID = deal.UserCreatorID,
            CommentText = deal.CommentText,
            CanManageFollowUp = followUp.Any(item => item.Id == deal.Id),
            CanChangeStatus = changeStatus.Any(item => item.Id == deal.Id)
        }).ToListAsync(ct);
        return new(deals, overdueCount);
    }

    public async Task<OverdueDealDetails?> GetDetailsAsync(Guid id, DateTime overdueBefore, CancellationToken ct)
    {
        var query = (await VisibleOverdueDealsAsync(overdueBefore, ct)).Where(deal => deal.Id == id);
        var reports = await access.ApplyAsync(db.Reports.AsNoTracking().Where(item => item.DealId == id), "View", ct);
        var preFactors = await access.ApplyAsync(db.PreFactors.AsNoTracking().Where(item => item.DealId == id), "View", ct);
        var factors = await access.ApplyAsync(db.Factors.AsNoTracking().Where(item => item.DealId == id), "View", ct);
        var viewableDeposits = await access.ApplyAsync(db.Accountancies.AsNoTracking().Where(item =>
            item.InvoiceType == InvoiceTypeEnum.پیش_فاکتور && item.AccType == AcEnum.واریزی && !item.IsDeleted), "View", ct);
        var deposits = viewableDeposits.Where(item => preFactors.Any(parent => parent.Id == item.pfid));
        var changeStatus = await access.ApplyAsync(db.Deals.AsNoTracking().Where(item => item.Id == id), "ChangeStatus", ct);
        return await query.Select(deal => new OverdueDealDetails
        {
            Id = deal.Id, CustomerId = deal.CustomerId, UserCreatorID = deal.UserCreatorID, FinancialStatus = deal.FinancialStatus,
            SerialNumber = deal.SerialNumber, Title = deal.Title, CustomerName = deal.CustomerName,
            CusCompanyName = deal.CusCompanyName, CustomerCode = deal.CustomerCode, MobileNumber = deal.MobileNumber,
            CreateDate = deal.CreateDate, UserCreator = deal.UserCreator, CommentText = deal.CommentText,
            OverdueFollowUpNote = deal.OverdueFollowUpNote, OverdueFollowUpAt = deal.OverdueFollowUpAt, Status = deal.Status,
            CanChangeStatus = changeStatus.Any(),
            ReportCount = reports.Count(),
            PreFactorCount = preFactors.Count(),
            PreFactorTotalAmount = preFactors.Sum(item => (decimal?)(item.SumTotalAmount + item.TotalTax - item.Discount)) ?? 0m,
            FactorCount = factors.Count(),
            FactorTotalAmount = factors.Sum(item => (decimal?)(item.SumTotalAmount + item.TotalTax - item.Discount)) ?? 0m,
            AccountancyCount = deposits.Count(),
            AccountancyTotalAmount = deposits.Where(item => item.PayType == PayTypeEnum.نقدی || item.PayType == PayTypeEnum.تهاتری)
                .Sum(item => item.credit) ?? 0m
        }).FirstOrDefaultAsync(ct);
    }
}
