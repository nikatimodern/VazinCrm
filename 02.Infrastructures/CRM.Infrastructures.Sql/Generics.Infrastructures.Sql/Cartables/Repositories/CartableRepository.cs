#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Cartables.Repositories;
using CRM.Core.Domain.ASettings.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Enum;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Querying;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.ExternalSoftwares.Enums;
using CRM.Core.Domain.ExternalSoftwares.Entites;
using CRM.Core.Domain.ExternalSoftwares;
using CRM.Core.Domain.Sepidar.Invoices.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Storage;
using System.Globalization;
using CRM.Core.Domain.Supplies.Enums;
using CRM.Infrastructures.Sql.Accountancies.QueryExtensions;
using CRM.Infrastructures.Sql.Querying;
using Microsoft.EntityFrameworkCore;
using CRM.Core.Domain.Factors.Enum;

namespace CRM.Infrastructures.Sql.Cartables.Repositories;
public sealed class CartableRepository(CRMContextDb db, Sepidar1ContextDb first, Sepidar2ContextDb second) : ICartableRepository
{
    public Task<ASetting?> GetSettingsAsync(CancellationToken ct) => db.ASettings.AsNoTracking().FirstOrDefaultAsync(ct);
    public Task<int> GetUnreadChatsAsync(string userId, CancellationToken ct) => db.MainChats.Where(f => f.ToUserId == userId || f.FromUserId == userId).SumAsync(f => f.Chats.Count(c => !c.Read && c.UserCreatorID != userId), ct);
    public Task<List<PreFactor>> GetOwnPreFactorsAsync(string userId, CancellationToken ct) => db.PreFactors.AsNoTracking().Where(f => f.UserCreatorID == userId).ToListAsync(ct);
    public Task<List<Factor>?> GetModalFactorsAsync(Guid id, int type, CancellationToken ct) => type switch
    {
        4 => Read(db.Factors.Where(f => f.DealId == id), ct),
        5 => Read(db.Factors.Where(f => f.PfactorID == id), ct),
        6 => Read(db.Factors.Where(f => f.Id == id), ct),
        7 => Read(db.Factors.Where(f => f.CustomerId == id && f.status == FactorStatus.تایید_شده), ct),
        _ => Task.FromResult<List<Factor>?>(null)};
    private async Task<List<Factor>?> Read(IQueryable<Factor> query, CancellationToken ct)
    {
        var factors = await query.AsNoTracking().ToListAsync(ct);
        await FillExternalFinancialMappingStateAsync(factors, ct);
        return factors;
    }

    private async Task FillExternalFinancialMappingStateAsync(IList<Factor> factors, CancellationToken ct)
    {
        if (factors.Count == 0)
            return;

        var factorIds = factors.Select(x => x.Id).ToArray();
        var mappings = await db.ExternalMappings.AsNoTracking()
            .Where(x => factorIds.Contains(x.EntityId)
                && x.EntityName == nameof(Factor)
                && x.MapType == ExternalMappingTypeEnum.فاکتور
                && x.ExEntityId != null && x.ExEntityId != "")
            .Select(x => new { x.EntityId, x.ExternalSoftwareId, x.ExEntityId })
            .ToListAsync(ct);

        var mappedSet = mappings.Select(x => x.EntityId).ToHashSet();
        var transferCounts = mappings
            .Where(x => !string.IsNullOrWhiteSpace(x.ExEntityId)
                && !x.ExEntityId.StartsWith(ExternalMapping.PendingIdPrefix, StringComparison.Ordinal))
            .Distinct()
            .GroupBy(x => x.EntityId)
            .ToDictionary(x => x.Key, x => x.Count());

        foreach (var factor in factors)
        {
            factor.HasExternalFinancialMapping = mappedSet.Contains(factor.Id);
            factor.ExternalTransferCount = transferCounts.GetValueOrDefault(factor.Id);
        }
    }
    public async Task<IList<PreFactor>> GetPreFactorsAsync(QueryFilter filter, CartableReadScope scope, int searchNumber, CancellationToken ct)
    {
        var pListQ = db.PreFactors.Include(p => p.Deal).Include(p => p.CustomerEntity).OrderByDescending(p => p.DateMiladi).ThenByDescending(p => p.CreateDate).AsQueryable();
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var ser = filter.Search;
            int? serNum = searchNumber;
            pListQ = pListQ.Where(s => EF.Functions.Like(s.AgentName, "%" + ser + "%") || EF.Functions.Like(s.Customer, "%" + ser + "%") || s.SerialNumber == serNum || s.CustomerEntity.CustomerCode == serNum);
        }

        if (filter.HasFilter)
        {
            pListQ = pListQ.ApplyFilter(filter, f => f.CustomerId, f => f.DateMiladi, f => f.UserCreatorID);
        }

        if (!scope.ReadAll)
        {
            pListQ = pListQ.Where(f => f.UserCreatorID == scope.UserId);
        }

        pListQ = filter.Type switch
        {
            5 => pListQ.Where(f => !f.Factors.Any()), // بدون فاکتور
            6 => pListQ.Where(f => f.Factors.Any()), // دارای فاکتور
            _ => pListQ
        };
        if (!filter.HasFilter)
        {
            pListQ = pListQ.Take(50);
        }

        var pList = await pListQ.AsNoTracking().ToListAsync(ct);
        return pList;
    }

    public async Task<IList<Factor>> GetFactorsAsync(QueryFilter filter, Guid? customerId, CartableReadScope scope, int searchNumber, CancellationToken ct)
    {
        var query = ApplyFactorSearch(ScopedFactors(filter, customerId, scope), filter.Search, searchNumber)
            .OrderByDescending(f => f.DateMiladi).ThenByDescending(f => f.CreateDate).AsQueryable();
        if (!filter.HasFilter && string.IsNullOrWhiteSpace(filter.Search) && string.IsNullOrEmpty(filter.EntityId))
            query = query.Take(50);

        var factors = await query.AsNoTracking().ToListAsync(ct);
        await FillExternalFinancialMappingStateAsync(factors, ct);
        return factors;
    }

    private IQueryable<Factor> ScopedFactors(QueryFilter filter, Guid? customerId, CartableReadScope scope)
    {
        var query = db.Factors.AsNoTracking().AsQueryable();
        if (!scope.ReadAll)
            query = query.Where(f => f.SelerId == scope.UserId);
        if (filter.HasFilter)
            query = query.ApplyFilter(filter, f => f.CustomerId, f => f.DateMiladi, f => f.SelerId);

        query = filter.Type switch
        {
            1 => query.Where(f => f.OfficialType == 1),
            2 => query.Where(f => f.OfficialType == 0),
            3 => query.Where(f => f.ParentReturnedId != null),
            _ => query
        };
        if (!string.IsNullOrEmpty(filter.EntityId))
        {
            if (!Guid.TryParse(filter.EntityId, out var preFactorId))
                return query.Where(f => false);
            query = query.Where(f => f.PfactorID == preFactorId);
        }
        else if (customerId.HasValue)
            query = query.Where(f => f.CustomerId == customerId);

        return query;
    }

    private static IQueryable<Factor> ApplyFactorSearch(IQueryable<Factor> query, string? search, int number)
    {
        if (string.IsNullOrWhiteSpace(search))
            return query;

        var term = search.Trim();
        return query.Where(f =>
            ((f.Customer ?? "") + " " + (f.AgentName ?? "")).Contains(term)
            || (number > 0 && (f.CustomerCode == number || f.SerialNumber == number)));
    }

    private static IQueryable<Factor> ApplyExternalCustomerSearch(IQueryable<Factor> query, string? search, int number)
    {
        if (string.IsNullOrWhiteSpace(search))
            return query;

        var term = search.Trim();
        return query.Where(f =>
            ((f.Customer ?? "") + " " + (f.AgentName ?? "")).Contains(term)
            || (number > 0 && f.CustomerCode == number));
    }

    public async Task<IReadOnlyList<CartableExternalInvoiceGroup>> GetExternalInvoiceGroupsAsync(
        QueryFilter filter, Guid? customerId, CartableReadScope scope, int searchNumber, CancellationToken ct)
    {
        var groups = new List<CartableExternalInvoiceGroup>();
        var softwares = await db.ExternalSoftwares.AsNoTracking()
            .Where(s => s.SoftwareType == SoftwareTypeEnum.حسابداری)
            .OrderBy(s => s.Title)
            .Select(s => new { s.Id, s.Title })
            .ToListAsync(ct);

        var eligible = ScopedFactors(filter, customerId, scope);
        var eligibleIds = eligible.Select(f => f.Id);
        var matchedIds = ApplyFactorSearch(eligible, filter.Search, searchNumber).Select(f => f.Id);

        foreach (var software in softwares)
        {
            ct.ThrowIfCancellationRequested();
            var mappings = db.ExternalMappings.AsNoTracking().Where(m =>
                m.ExternalSoftwareId == software.Id
                && m.EntityName == nameof(Factor)
                && m.MapType == ExternalMappingTypeEnum.فاکتور
                && m.ExEntityName == nameof(Invoice)
                && m.ExEntityId != null && m.ExEntityId != ""
                && eligibleIds.Contains(m.EntityId));

            if (!await mappings.AnyAsync(ct))
                continue;

            var external = ResolveAccountingContext(software.Id);
            if (external == null)
            {
                groups.Add(new(software.Id, software.Title, new List<Invoice>(), true));
                continue;
            }

            try
            {
                // Only customer matches are shared across systems; invoice numbers are source-specific.
                var localReferences = await mappings.Where(m => matchedIds.Contains(m.EntityId))
                    .Select(m => m.ExEntityId).Distinct().ToListAsync(ct);
                var authorizedIds = new HashSet<int>(ParseInvoiceIds(localReferences));

                // Search the actual external invoice Number, not its database primary key.
                // Intersect external hits with mappings belonging to the actor's scoped factors.
                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    var term = filter.Search.Trim();
                    var externalHits = await external.vwInvoice.AsNoTracking()
                        .Where(x => (searchNumber > 0 && x.Number == searchNumber)
                            || (x.CustomerPartyName ?? "").Contains(term))
                        .Select(x => x.InvoiceId).ToListAsync(ct);

                    foreach (var batch in externalHits.Where(id => !authorizedIds.Contains(id)).Distinct().Chunk(350))
                    {
                        var references = batch.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray();
                        var mappedReferences = await mappings.Where(m => references.Contains(m.ExEntityId))
                            .Select(m => m.ExEntityId).Distinct().ToListAsync(ct);
                        authorizedIds.UnionWith(ParseInvoiceIds(mappedReferences));
                    }
                }

                var invoices = new List<Invoice>();
                foreach (var batch in authorizedIds.Chunk(350))
                {
                    invoices.AddRange(await external.vwInvoice.AsNoTracking()
                        .Where(x => batch.Contains(x.InvoiceId)).ToListAsync(ct));
                }

                if (invoices.Count > 0)
                {
                    var links = new List<(int InvoiceId, Guid ParentId)>();
                    foreach (var batch in invoices.Select(x => x.InvoiceId.ToString(CultureInfo.InvariantCulture)).Distinct().Chunk(350))
                    {
                        var rows = await mappings.Where(m => batch.Contains(m.ExEntityId))
                            .Select(m => new { m.ExEntityId, m.EntityId }).ToListAsync(ct);
                        links.AddRange(rows.Select(m => (int.Parse(m.ExEntityId, CultureInfo.InvariantCulture), m.EntityId)));
                    }
                    var parents = links.GroupBy(x => x.InvoiceId)
                        .ToDictionary(g => g.Key, g => g.Select(x => x.ParentId).Distinct().ToArray());
                    groups.Add(new(software.Id, software.Title, invoices
                        .OrderByDescending(x => x.Date).ThenByDescending(x => x.Number).ToList(), ParentIds: parents));
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested
                && (ex is SqlException or TimeoutException or RetryLimitExceededException))
            {
                // A failed accounting connection must not hide ERP or other software results.
                groups.Add(new(software.Id, software.Title, new List<Invoice>(), true));
            }
        }

        return groups;
    }

    public async Task<IList<Factor>> GetMappedFactorsByInvoiceNumberAsync(
        QueryFilter filter, Guid? customerId, CartableReadScope scope, int number,
        IReadOnlyList<CartableExternalInvoiceGroup> groups, CancellationToken ct)
    {
        var factorIds = new HashSet<Guid>();

        var eligible = ScopedFactors(filter, customerId, scope);
        var eligibleIds = eligible.Select(f => f.Id);
        foreach (var group in groups.Where(g => !g.Unavailable))
        {
            var references = group.Invoices.Where(x => number <= 0 || x.Number == number)
                .Select(x => x.InvoiceId.ToString(CultureInfo.InvariantCulture)).Distinct();
            foreach (var batch in references.Chunk(350))
            {
                var ids = await db.ExternalMappings.AsNoTracking()
                    .Where(m => m.ExternalSoftwareId == group.SoftwareId
                        && m.EntityName == nameof(Factor)
                        && m.MapType == ExternalMappingTypeEnum.فاکتور
                        && m.ExEntityName == nameof(Invoice)
                        && batch.Contains(m.ExEntityId)
                        && eligibleIds.Contains(m.EntityId))
                    .Select(m => m.EntityId).Distinct().ToListAsync(ct);
                factorIds.UnionWith(ids);
            }
        }

        var factors = new List<Factor>();
        foreach (var batch in factorIds.Chunk(350))
            factors.AddRange(await eligible.Where(f => batch.Contains(f.Id)).ToListAsync(ct));

        await FillExternalFinancialMappingStateAsync(factors, ct);
        return factors;
    }

    private SepidarContextDbBase? ResolveAccountingContext(Guid softwareId)
    {
        if (softwareId == ExternalSoftwareIds.Sepidar1SoftwareId)
            return first;
        if (softwareId == ExternalSoftwareIds.Sepidar2SoftwareId)
            return second;
        return null;
    }

    private static IEnumerable<int> ParseInvoiceIds(IEnumerable<string> references)
    {
        foreach (var reference in references)
        {
            if (int.TryParse(reference, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
                yield return id;
        }
    }

    public async Task<CartableSupplyData> GetSupplyAsync(string? search, int type, CartableReadScope scope, int searchNumber, CancellationToken ct)
    {
        var queryBase = db.PreFactors.Include(pf => pf.CustomerEntity).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var serialVal = searchNumber;
            queryBase = queryBase.Where(s =>
                EF.Functions.Like(s.AgentName, $"%{search}%") ||
                EF.Functions.Like(s.Customer, $"%{search}%") ||
                s.SerialNumber == serialVal ||
                (serialVal > 0 && db.OrderHeads.Any(order => order.Prefactor == s.Id && order.OrderNumber == serialVal)));
        }
        else if (!scope.SupplyAdmin)
        {
            queryBase = queryBase.Where(f => f.UserTaminId == Guid.Parse(scope.UserId));
        }

        var filterCounts = new Dictionary<int, int>
        {
            [-1] = await queryBase.CountAsync(s => s.Pftype >= (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین, ct),
            [1] = await queryBase.CountAsync(s => s.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین, ct),
            [2] = await queryBase.CountAsync(s => s.Pftype > (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین, ct),
        };
        var query = type switch
        {
            -1 => queryBase.Where(s => s.Pftype >= (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین),
            1 => queryBase.Where(s => s.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین),
            2 => queryBase.Where(s => s.Pftype > (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین),
            _ => queryBase
        };
        var preFactors = await query.OrderByDescending(f => f.ModifyDate).Take(100).Include(f => f.PreFactorItems).ToListAsync(ct);
        var pfIds = preFactors.Select(f => f.Id).ToList();
        // Fetch all voucher numbers for the displayed pre-factors in one query.
        var orders = await db.OrderHeads.AsNoTracking()
            .Where(order => order.Prefactor.HasValue && pfIds.Contains(order.Prefactor.Value))
            .Select(order => new { PreFactorId = order.Prefactor!.Value, order.OrderNumber })
            .Distinct()
            .OrderBy(order => order.OrderNumber)
            .ToListAsync(ct);
        var orderNumbersByPreFactor = orders
            .GroupBy(order => order.PreFactorId)
            .ToDictionary(group => group.Key, group => group.Select(order => order.OrderNumber).ToList());
        var supplies = await db.Supplies.Where(f => pfIds.Contains(f.PfId)).GroupBy(f => f.PfId).Select(f => new { pfId = f.Key, totalAmount = f.Sum(g => g.TotalAmount), //totalWeight = f.Where(g => g.SupplyType == SupplyTypeEnum.هزینه_تولید).Sum(g => Convert.ToDecimal(g.Weight)),
        totalItems = f.Where(g => g.SupplyType == SupplyTypeEnum.هزینه_تولید).GroupBy(g => g.PfItemId).Count() }).ToListAsync(ct);
        foreach (var pf in preFactors)
        {
            var s = supplies.FirstOrDefault(f => f.pfId == pf.Id);
            if (s == null)
            {
                pf.NoSupply = true;
                continue;
            }

            //var pfItemsWeight = pf.PreFactorItems.Sum(x => Convert.ToDecimal(x?.WeightCount));
            var pfItemsCount = pf.PreFactorItems.Count;
            pf.TotalSupplyAmount = s.totalAmount;
            pf.SupplyMismatch = s.totalItems != pfItemsCount; //|| s.totalWeight != pfItemsWeight;
        }

        return new(preFactors, filterCounts, orderNumbersByPreFactor);
    }

    public async Task<CartableFinancialData> GetFinancialAsync(string? search, int type, int searchNumber, CancellationToken ct)
    {
        var baseQuery = db.PreFactors.Include(pf => pf.CustomerEntity).OrderByDescending(g => g.ModifyDate).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            baseQuery = baseQuery.Where(f => f.AgentName.Contains(search) || f.Customer.Contains(search) || f.SerialNumber == searchNumber);
        }

        const int pending = (int)PreFactorEnum.در_انتظار_تایید_مالی;
        int[] approved = [(int)PreFactorEnum.در_انتظار_تولید, (int)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد];
        var filterCounts = new Dictionary<int, int>
        {
            [-1] = await baseQuery.Where(s => approved.Contains(s.Pftype) || s.Pftype == pending || s.AcceptedFinancial != null).CountAsync(ct),
            [1] = await baseQuery.Where(s => s.Pftype == pending).CountAsync(ct),
            [2] = await baseQuery.Where(s => approved.Contains(s.Pftype) || s.AcceptedFinancial == true).CountAsync(ct),
            [3] = await baseQuery.Where(s => s.AcceptedFinancial == false).CountAsync(ct),
        };
        var query = type switch
        {
            -1 => baseQuery.Where(f => approved.Contains(f.Pftype) || f.Pftype == pending || f.AcceptedFinancial != null),
            1 => baseQuery.Where(f => f.Pftype == pending),
            2 => baseQuery.Where(f => approved.Contains(f.Pftype) || f.AcceptedFinancial == true),
            3 => baseQuery.Where(f => f.AcceptedFinancial == false),
            _ => baseQuery
        };
        query = string.IsNullOrEmpty(search) ? query.Take(100) : query;
        var result = await query.Select(pf => new CartableFinancialRow { PreFactor = pf, ReceiveAmount = db.Accountancies.AsNoTracking().ForPreFactor().NotVosoled().Where(a => a.pfid == pf.Id).Sum(f => f.AccType == AcEnum.واریزی ? f.credit : -f.BackWard) ?? 0, NotAcceptedFiAccCount = db.Accountancies.AsNoTracking().ForPreFactor().OnlyFinancial().Count(a => a.pfid == pf.Id && a.Status != AccStatusEnum.تایید_شده), NotAcceptedMdAccCount = db.Accountancies.AsNoTracking().ForPreFactor().OnlyTamin().Count(a => a.pfid == pf.Id && a.Status != AccStatusEnum.تایید_شده), TotalAccCount = db.Accountancies.AsNoTracking().ForPreFactor().Count(a => a.pfid == pf.Id), }).ToListAsync(ct);
        return new(result, filterCounts);
    }

    public async Task<CartableSalesData> GetSalesAsync(string? search, int type, int searchNumber, CancellationToken ct)
    {
        var baseQuery = db.PreFactors.Include(pf => pf.CustomerEntity).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var serialVal = searchNumber;
            baseQuery = baseQuery.Where(s => EF.Functions.Like(s.AgentName, $"%{search}%") || EF.Functions.Like(s.Customer, $"%{search}%") || s.SerialNumber == serialVal);
        }

        const int pending = (int)PreFactorEnum.در_انتظار_تایید_مدیر_فروش;
        var approved = new[]
        {
            (int)PreFactorEnum.در_انتظار_تولید,
            (int)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد,
            (int)PreFactorEnum.در_انتظار_تایید_مالی
        };
        var filterCounts = new Dictionary<int, int>
        {
            [-1] = await baseQuery.Where(s => approved.Contains(s.Pftype) || s.Pftype == pending).CountAsync(ct),
            [1] = await baseQuery.Where(s => s.Pftype == pending).CountAsync(ct),
            [2] = await baseQuery.Where(s => approved.Contains(s.Pftype)).CountAsync(ct),
        };
        var query = type switch
        {
            -1 => baseQuery.Where(s => approved.Contains(s.Pftype) || s.Pftype == pending),
            1 => baseQuery.Where(s => s.Pftype == pending),
            2 => baseQuery.Where(s => approved.Contains(s.Pftype)),
            _ => baseQuery
        };
        var pList = await (
            from pf in query
            let receiveAmount = db.Accountancies.ForPreFactor().NotVosoled().Where(a => a.pfid == pf.Id).Sum(f => f.AccType == AcEnum.واریزی ? (f.credit ?? 0) : -(f.BackWard ?? 0))select new CartableSalesRow
            {
                PreFactor = pf,
                ReceiveAmount = receiveAmount,
                SumTotalAmountTax = pf.SumTotalAmount + pf.TotalTax - pf.Discount,
                PaymentAmount = pf.SumTotalAmount + pf.TotalTax - pf.Discount - receiveAmount
            }

        ).OrderByDescending(f => f.PreFactor.AcceptedFinancial == false).ThenByDescending(f => f.ReceiveAmount != 0).ThenByDescending(f => f.PreFactor.ModifyDate).Take(100).ToListAsync(ct);
        return new(pList, filterCounts);
    }
}
