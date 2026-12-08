#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Cartables.Repositories;
using CRM.Core.Domain.AccessCatalog.Repositories;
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
public sealed class CartableRepository(CRMContextDb db, Sepidar1ContextDb first, Sepidar2ContextDb second, IDocumentReadAccess access) : ICartableRepository
{
    public Task<ASetting?> GetSettingsAsync(CancellationToken ct) => db.ASettings.AsNoTracking().FirstOrDefaultAsync(ct);
    public async Task<int> GetUnreadChatsAsync(string userId, CancellationToken ct)
    {
        if (!await access.HasAsync("Chat", "View", ct)) return 0;
        return await db.MainChats.AsNoTracking().Where(f => !f.IsDeleted && (f.ToUserId == userId || f.FromUserId == userId))
            .SumAsync(f => f.Chats.Count(c => !c.IsDeleted && !c.Read && c.UserCreatorID != userId), ct);
    }
    public async Task<List<PreFactor>> GetOwnPreFactorsAsync(string userId, CancellationToken ct) =>
        await (await access.PreFactorsAsync(db.PreFactors.AsNoTracking().Where(f => f.UserCreatorID == userId), "View", ct)).ToListAsync(ct);
    public Task<List<Factor>?> GetModalFactorsAsync(Guid id, int type, CancellationToken ct) => type switch
    {
        4 => Read(db.Factors.Where(f => f.DealId == id), ct),
        5 => Read(db.Factors.Where(f => f.PfactorID == id), ct),
        6 => Read(db.Factors.Where(f => f.Id == id), ct),
        7 => Read(db.Factors.Where(f => f.CustomerId == id && f.status == FactorStatus.تایید_شده), ct),
        _ => Task.FromResult<List<Factor>?>(null)};
    private async Task<List<Factor>?> Read(IQueryable<Factor> query, CancellationToken ct)
    {
        var factors = await (await access.FactorsAsync(query.AsNoTracking(), "View", ct)).ToListAsync(ct);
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
    private async Task<IQueryable<PreFactor>> ScopedPreFactorListAsync(QueryFilter filter, CartableReadScope scope, int searchNumber, CancellationToken ct)
    {
        var pListQ = await access.PreFactorsAsync(db.PreFactors.Include(p => p.Deal).Include(p => p.CustomerEntity).OrderByDescending(p => p.DateMiladi).ThenByDescending(p => p.CreateDate), "View", ct);
        if (scope.ExportExcel) pListQ = await access.PreFactorsAsync(pListQ, "ExportExcel", ct);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var ser = filter.Search;
            int? serNum = searchNumber;
            var visibleOrders = await access.ApplyAsync(db.OrderHeads.AsNoTracking().Where(o => !o.IsDeleted), "View", ct);
            pListQ = pListQ.Where(s => EF.Functions.Like(s.AgentName, "%" + ser + "%") || EF.Functions.Like(s.Customer, "%" + ser + "%") || s.SerialNumber == serNum || s.CustomerEntity.CustomerCode == serNum ||
                (searchNumber > 0 && visibleOrders.Any(order => order.Prefactor == s.Id && order.OrderNumber == searchNumber)));
        }

        if (filter.HasFilter)
        {
            pListQ = pListQ.ApplyFilter(filter, f => f.CustomerId, f => f.DateMiladi, f => f.UserCreatorID);
        }

        var visibleFactors = await access.FactorsAsync(db.Factors.AsNoTracking(), "View", ct);
        pListQ = filter.Type switch
        {
            5 => pListQ.Where(f => !visibleFactors.Any(x => x.PfactorID == f.Id)),
            6 => pListQ.Where(f => visibleFactors.Any(x => x.PfactorID == f.Id)),
            _ => pListQ
        };
        return pListQ.AsNoTracking();
    }

    public async Task<IList<PreFactor>> GetPreFactorsAsync(QueryFilter filter, CartableReadScope scope, int searchNumber, CancellationToken ct)
    {
        var query = await ScopedPreFactorListAsync(filter, scope, searchNumber, ct);
        if (!filter.HasFilter) query = query.Take(50);
        return await query.ToListAsync(ct);
    }

    public async Task<CartablePreFactorPage> GetPreFactorPageAsync(QueryFilter filter, CartableReadScope scope, int searchNumber,
        CartablePreFactorListOptions options, CancellationToken ct)
    {
        var query = await ScopedPreFactorListAsync(filter, scope, searchNumber, ct);
        if (options.Stage is int stage)
            query = stage switch
            {
                12 => query.Where(p => p.HasReturned && p.Pftype >= 0 && p.Pftype <= 7 &&
                    p.PrePftype >= 0 && p.PrePftype <= 7 && p.PrePftype > p.Pftype &&
                    p.ReturnFromPftype >= 1 && p.ReturnFromPftype <= 7 && !p.IsDeleted),
                13 => query.Where(p => p.AcceptedFinancial == false),
                _ => query.Where(p => p.Pftype == stage)
            };
        // A pending queue is the intersection of View and exact record approval authority.
        // Never use a role name or a capability flag alone to select pending records.
        var candidates = db.PreFactors.AsNoTracking().Where(p => !p.IsDeleted);
        var pendingSupply = (await access.PreFactorsAsync(candidates.Where(p => p.Pftype == 1), "ApproveTamin", ct)).Select(p => p.Id);
        var pendingSales = (await access.PreFactorsAsync(candidates.Where(p => p.Pftype == 4), "ApproveSales", ct)).Select(p => p.Id);
        var pendingFinancial = (await access.PreFactorsAsync(candidates.Where(p => p.Pftype == 5 && p.AcceptedFinancial != true), "ApproveFinancial", ct)).Select(p => p.Id);
        var pending = query.Where(p => pendingSupply.Contains(p.Id) || pendingSales.Contains(p.Id) || pendingFinancial.Contains(p.Id));

        // History is read-only under the existing parent View scope. Stage-dependent write
        // conditions must not hide a record after its approval stage has been passed.
        var supply = await access.HasCapabilityAsync("PreFactor", "ApproveTamin", ct);
        var sales = await access.HasCapabilityAsync("PreFactor", "ApproveSales", ct);
        var financial = await access.HasCapabilityAsync("PreFactor", "ApproveFinancial", ct);
        var viewOnly = !supply && !sales && !financial;
        var approved = query.Where(p =>
            (supply && p.Pftype >= 2 && p.Pftype <= 7) ||
            (sales && p.Pftype >= 5 && p.Pftype <= 7) ||
            ((financial || viewOnly) && (p.AcceptedFinancial == true || p.Pftype == 6 || p.Pftype == 7)));
        var rejected = query.Where(p =>
            ((financial || viewOnly) && p.AcceptedFinancial == false) ||
            ((sales || viewOnly) && p.Pftype == (int)PreFactorEnum.برگشت_خورده_از_طرف_مدیر_فروش) ||
            (p.HasReturned && p.Pftype >= 0 && p.Pftype <= 7 && p.PrePftype >= 0 && p.PrePftype <= 7 &&
                p.PrePftype > p.Pftype && !p.IsDeleted &&
                (((supply || viewOnly) && p.ReturnFromPftype >= 1 && p.ReturnFromPftype <= 3) ||
                 ((sales || viewOnly) && p.ReturnFromPftype == 4) ||
                 ((financial || viewOnly) && p.ReturnFromPftype >= 5 && p.ReturnFromPftype <= 6))));
        var queues = new Dictionary<int, IQueryable<PreFactor>>
        {
            [-1] = query, [1] = pending, [2] = approved, [3] = rejected
        };
        var selectedStatus = queues.ContainsKey(options.ApprovalStatus) ? options.ApprovalStatus : -1;
        query = queues[selectedStatus];
        var counts = new Dictionary<int, int>();
        if (scope.ExportExcel)
            counts[selectedStatus] = await query.CountAsync(ct);
        else
            foreach (var queue in queues)
                counts[queue.Key] = await queue.Value.CountAsync(ct);
        var total = counts[selectedStatus];
        var size = Math.Clamp(options.PageSize, 1, 100);
        var page = Math.Clamp(options.Page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)size)));
        var ordered = query.OrderByDescending(p => p.ModifyDate).ThenByDescending(p => p.CreateDate).ThenBy(p => p.Id);
        var data = scope.ExportExcel
            ? await ordered.ToListAsync(ct)
            : await ordered.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new(data, total, page, size) { FilterCounts = counts };
    }

    public async Task<IList<Factor>> GetFactorsAsync(QueryFilter filter, Guid? customerId, CartableReadScope scope, int searchNumber, CancellationToken ct)
    {
        var query = ApplyFactorSearch(await ScopedFactorsAsync(filter, customerId, scope, ct), filter.Search, searchNumber)
            .OrderByDescending(f => f.DateMiladi).ThenByDescending(f => f.CreateDate).AsQueryable();
        if (!filter.HasFilter && string.IsNullOrWhiteSpace(filter.Search) && string.IsNullOrEmpty(filter.EntityId))
            query = query.Take(50);

        var factors = await query.AsNoTracking().ToListAsync(ct);
        await FillExternalFinancialMappingStateAsync(factors, ct);
        return factors;
    }

    private async Task<IQueryable<Factor>> ScopedFactorsAsync(QueryFilter filter, Guid? customerId, CartableReadScope scope, CancellationToken ct)
    {
        var query = await access.FactorsAsync(db.Factors.AsNoTracking().AsQueryable(), "View", ct);
        if (scope.ExportExcel) query = await access.FactorsAsync(query, "ExportExcel", ct);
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
        if (!await access.HasAsync("Factor", "ViewExternal", ct)) return groups;
        var softwares = await db.ExternalSoftwares.AsNoTracking()
            .Where(s => s.SoftwareType == SoftwareTypeEnum.حسابداری)
            .OrderBy(s => s.Title)
            .Select(s => new { s.Id, s.Title })
            .ToListAsync(ct);

        var local = await access.FactorsAsync(db.Factors.AsNoTracking(), "View", ct);
        if (filter.HasFilter) local = local.ApplyFilter(filter, f => f.CustomerId, f => f.DateMiladi, f => f.SelerId);
        local = filter.Type switch
        {
            1 => local.Where(f => f.OfficialType == 1),
            2 => local.Where(f => f.OfficialType == 0),
            3 => local.Where(f => f.ParentReturnedId != null),
            _ => local
        };
        int? quotationNumber = null;
        if (!string.IsNullOrEmpty(filter.EntityId))
        {
            if (!Guid.TryParse(filter.EntityId, out var pfId)) return groups;
            local = local.Where(f => f.PfactorID == pfId);
            var quotations = await access.PreFactorsAsync(db.PreFactors.AsNoTracking().Where(p => p.Id == pfId), "View", ct);
            quotationNumber = await quotations.Select(p => (int?)p.SerialNumber).FirstOrDefaultAsync(ct);
            if (!quotationNumber.HasValue) return groups;
        }
        else if (customerId.HasValue) local = local.Where(f => f.CustomerId == customerId);
        var localIds = local.Select(f => f.Id);
        var localMatches = ApplyExternalCustomerSearch(local, filter.Search, searchNumber).Select(f => f.Id);
        var requestedCustomer = customerId ?? (filter.HasFilter && filter.FilterCustomer ? filter.CustomerId : null);
        if (requestedCustomer is Guid requestedId)
        {
            var customers = await access.ApplyAsync(db.Customers.AsNoTracking().Where(customer => customer.Id == requestedId), "View", ct);
            if (!await customers.AnyAsync(ct)) return groups;
        }
        var filterOwner = filter.HasFilter && filter.FilterUser;
        var sourceSpecific = filterOwner || filter.Type == 3;

        foreach (var software in softwares)
        {
            ct.ThrowIfCancellationRequested();
            var external = ResolveAccountingContext(software.Id);
            if (external == null)
            {
                groups.Add(new(software.Id, software.Title, new List<Invoice>(), true));
                continue;
            }
            try
            {
                var mappings = db.ExternalMappings.AsNoTracking().Where(m =>
                    m.ExternalSoftwareId == software.Id && m.EntityName == nameof(Factor)
                    && m.MapType == ExternalMappingTypeEnum.فاکتور && m.ExEntityName == nameof(Invoice)
                    && localIds.Contains(m.EntityId));
                var mappedIds = ParseInvoiceIds(await mappings.Where(m => localMatches.Contains(m.EntityId))
                    .Select(m => m.ExEntityId).Distinct().ToListAsync(ct)).ToHashSet();
                var invoices = new Dictionary<int, Invoice>();
                foreach (var batch in mappedIds.Chunk(350))
                    foreach (var invoice in await external.vwInvoice.AsNoTracking().Where(x => batch.Contains(x.InvoiceId)).ToListAsync(ct))
                        invoices[invoice.InvoiceId] = invoice;

                // ERP owner/return filters have no equivalent in external invoices without
                // an association. All other searches can query the accounting source itself.
                if (!sourceSpecific)
                {
                    var direct = external.vwInvoice.AsNoTracking().AsQueryable();
                    if (filter.HasFilter && filter.FilterDate)
                        direct = direct.Where(x => x.Date >= filter.From && x.Date <= filter.To);
                    if (filter.Type == 1) direct = direct.Where(x => x.Tax != null && x.Tax != 0);
                    if (filter.Type == 2) direct = direct.Where(x => x.Tax == null || x.Tax == 0);
                    if (!string.IsNullOrEmpty(filter.EntityId))
                        direct = quotationNumber.HasValue ? direct.Where(x => x.QuotationNumber == quotationNumber.Value) : direct.Where(x => false);
                    if (requestedCustomer.HasValue)
                    {
                        var customerRefs = ParseInvoiceIds(await db.ExternalMappings.AsNoTracking()
                            .Where(m => m.ExternalSoftwareId == software.Id && m.EntityId == requestedCustomer.Value
                                && m.EntityName == "Customer" && m.MapType == ExternalMappingTypeEnum.مشتری)
                            .Select(m => m.ExEntityId).ToListAsync(ct)).ToArray();
                        direct = direct.Where(x => x.CustomerPartyRef.HasValue && customerRefs.Contains(x.CustomerPartyRef.Value));
                    }
                    if (!string.IsNullOrWhiteSpace(filter.Search))
                    {
                        var term = filter.Search.Trim();
                        direct = direct.Where(x => (searchNumber > 0 && x.Number == searchNumber)
                            || (x.CustomerPartyName ?? "").Contains(term));
                    }
                    if (!string.IsNullOrWhiteSpace(filter.Search) || quotationNumber.HasValue || requestedCustomer.HasValue)
                        foreach (var invoice in await direct.OrderByDescending(x => x.Date).ThenByDescending(x => x.Number).Take(100).ToListAsync(ct))
                            invoices[invoice.InvoiceId] = invoice;
                }
                // Numeric searches must also find mapped external invoice numbers, even
                // when they differ from the ERP number. Respect explicit ERP-only filters.
                if (searchNumber > 0 && sourceSpecific)
                {
                    var hits = await external.vwInvoice.AsNoTracking().Where(x => x.Number == searchNumber).ToListAsync(ct);
                    var references = hits.Select(x => x.InvoiceId.ToString(CultureInfo.InvariantCulture)).ToArray();
                    var allowed = ParseInvoiceIds(await mappings.Where(m => references.Contains(m.ExEntityId)).Select(m => m.ExEntityId).ToListAsync(ct)).ToHashSet();
                    foreach (var invoice in hits.Where(x => allowed.Contains(x.InvoiceId))) invoices[invoice.InvoiceId] = invoice;
                }

                if (invoices.Count > 0)
                {
                    var links = new List<(int InvoiceId, Guid ParentId)>();
                    foreach (var batch in invoices.Values.Select(x => x.InvoiceId.ToString(CultureInfo.InvariantCulture)).Distinct().Chunk(350))
                    {
                        var rows = await mappings.Where(m => batch.Contains(m.ExEntityId))
                            .Select(m => new { m.ExEntityId, m.EntityId }).ToListAsync(ct);
                        links.AddRange(rows.Select(m => (int.Parse(m.ExEntityId, CultureInfo.InvariantCulture), m.EntityId)));
                    }
                    var parents = links.GroupBy(x => x.InvoiceId)
                        .ToDictionary(g => g.Key, g => g.Select(x => x.ParentId).Distinct().ToArray());
                    groups.Add(new(software.Id, software.Title, invoices.Values
                        .OrderByDescending(x => x.Date).ThenByDescending(x => x.Number).ToList(), ParentIds: parents));
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested
                && (ex is SqlException or TimeoutException or RetryLimitExceededException))
            {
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

        var eligible = await ScopedFactorsAsync(filter, customerId, scope, ct);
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
        var queryBase = await access.PreFactorsAsync(db.PreFactors.Include(pf => pf.CustomerEntity).AsQueryable(), "View", ct);
        var visibleOrders = await access.ApplyAsync(db.OrderHeads.AsNoTracking(), "View", ct);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var serialVal = searchNumber;
            queryBase = queryBase.Where(s =>
                EF.Functions.Like(s.AgentName, $"%{search}%") ||
                EF.Functions.Like(s.Customer, $"%{search}%") ||
                s.SerialNumber == serialVal ||
                (serialVal > 0 && visibleOrders.Any(order => order.Prefactor == s.Id && order.OrderNumber == serialVal)));
        }
        else if (!access.IsEnforced("PreFactor") && !scope.SupplyAdmin)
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
        var orders = await visibleOrders
            .Where(order => order.Prefactor.HasValue && pfIds.Contains(order.Prefactor.Value))
            .Select(order => new { PreFactorId = order.Prefactor!.Value, order.OrderNumber })
            .Distinct()
            .OrderBy(order => order.OrderNumber)
            .ToListAsync(ct);
        var orderNumbersByPreFactor = orders
            .GroupBy(order => order.PreFactorId)
            .ToDictionary(group => group.Key, group => group.Select(order => order.OrderNumber).ToList());
        var allSupplies = db.Supplies.AsNoTracking().Where(f => pfIds.Contains(f.PfId));
        var visibleSupplies = await access.ApplyAsync(allSupplies, "View", ct);
        var fullSupplyAccess = await access.HasAsync("Supply", "View", ct);
        var allSupplyCounts = await allSupplies.GroupBy(x => x.PfId).Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var supplies = await visibleSupplies.GroupBy(f => f.PfId).Select(f => new { pfId = f.Key, count = f.Count(), totalAmount = f.Sum(g => g.TotalAmount), //totalWeight = f.Where(g => g.SupplyType == SupplyTypeEnum.هزینه_تولید).Sum(g => Convert.ToDecimal(g.Weight)),
        totalItems = f.Where(g => g.SupplyType == SupplyTypeEnum.هزینه_تولید).GroupBy(g => g.PfItemId).Count() }).ToListAsync(ct);
        foreach (var pf in preFactors)
        {
            var s = supplies.FirstOrDefault(f => f.pfId == pf.Id);
            pf.CanShowSupplyTotals = fullSupplyAccess || (s != null && s.count == allSupplyCounts.GetValueOrDefault(pf.Id));
            if (!pf.CanShowSupplyTotals) continue;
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
        var baseQuery = await access.PreFactorsAsync(db.PreFactors.Include(pf => pf.CustomerEntity).OrderByDescending(g => g.ModifyDate), "View", ct);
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
        var allStatements = db.Accountancies.AsNoTracking().ForPreFactor();
        var visibleStatements = await access.ApplyAsync(allStatements, "View", ct);
        // Compose custom query extensions outside the correlated SQL expression.
        var unsettledStatements = visibleStatements.NotVosoled();
        var financialStatements = visibleStatements.OnlyFinancial();
        var supplyStatements = visibleStatements.OnlyTamin();
        var fullStatementAccess = await access.HasAsync("Accountancy", "View", ct);
        var result = await query.Select(pf => new CartableFinancialRow
        {
            PreFactor = pf,
            ReceiveAmount = unsettledStatements.Where(a => a.pfid == pf.Id)
                .Sum(f => f.AccType == AcEnum.واریزی ? f.credit : -f.BackWard) ?? 0,
            NotAcceptedFiAccCount = financialStatements.Count(a => a.pfid == pf.Id && a.Status != AccStatusEnum.تایید_شده),
            NotAcceptedMdAccCount = supplyStatements.Count(a => a.pfid == pf.Id && a.Status != AccStatusEnum.تایید_شده),
            TotalAccCount = visibleStatements.Count(a => a.pfid == pf.Id),
            CanShowAccountancyTotals = fullStatementAccess || (visibleStatements.Any(a => a.pfid == pf.Id) &&
                !allStatements.Any(a => a.pfid == pf.Id && !visibleStatements.Any(v => v.Id == a.Id))),
            // Approval is a business invariant, not an aggregate of visible rows.
            AllStatementsApproved = allStatements.Any(a => a.pfid == pf.Id) &&
                !allStatements.Any(a => a.pfid == pf.Id && a.Status != AccStatusEnum.تایید_شده)
        }).ToListAsync(ct);
        return new(result, filterCounts);
    }

    public async Task<CartableSalesData> GetSalesAsync(string? search, int type, int searchNumber, CancellationToken ct)
    {
        var baseQuery = await access.PreFactorsAsync(db.PreFactors.Include(pf => pf.CustomerEntity).AsQueryable(), "View", ct);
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
        var allStatements = db.Accountancies.AsNoTracking().ForPreFactor();
        var visibleStatements = await access.ApplyAsync(allStatements, "View", ct);
        // Expand NotVosoled to a Where expression before EF translates the projection.
        var unsettledStatements = visibleStatements.NotVosoled();
        var fullStatementAccess = await access.HasAsync("Accountancy", "View", ct);
        var pList = await (
            from pf in query
            let receiveAmount = unsettledStatements.Where(a => a.pfid == pf.Id).Sum(f => f.AccType == AcEnum.واریزی ? (f.credit ?? 0) : -(f.BackWard ?? 0))
            select new CartableSalesRow
            {
                PreFactor = pf,
                ReceiveAmount = receiveAmount,
                CanShowAccountancyTotals = fullStatementAccess || (visibleStatements.Any(a => a.pfid == pf.Id) &&
                    !allStatements.Any(a => a.pfid == pf.Id && !visibleStatements.Any(v => v.Id == a.Id))),
                SumTotalAmountTax = pf.SumTotalAmount + pf.TotalTax - pf.Discount,
                PaymentAmount = pf.SumTotalAmount + pf.TotalTax - pf.Discount - receiveAmount
            }

        ).OrderByDescending(f => f.PreFactor.AcceptedFinancial == false).ThenByDescending(f => f.ReceiveAmount != 0).ThenByDescending(f => f.PreFactor.ModifyDate).Take(100).ToListAsync(ct);
        return new(pList, filterCounts);
    }
}
