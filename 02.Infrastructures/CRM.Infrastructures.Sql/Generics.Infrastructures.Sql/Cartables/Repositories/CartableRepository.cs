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
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Querying;
using CRM.Core.Domain.ExternalSoftwares.Enums;
using CRM.Core.Domain.ExternalSoftwares.Entites;
using CRM.Core.Domain.ExternalSoftwares;
using CRM.Core.Domain.Sepidar.Invoices.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Storage;
using System.Globalization;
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
    private async Task<IQueryable<PreFactor>> ScopedPreFactorListAsync(QueryFilter filter, bool exportExcel, int searchNumber, CancellationToken ct)
    {
        var pListQ = await access.PreFactorsAsync(db.PreFactors.Include(p => p.Deal).Include(p => p.CustomerEntity).OrderByDescending(p => p.DateMiladi).ThenByDescending(p => p.CreateDate), "View", ct);
        if (exportExcel) pListQ = await access.PreFactorsAsync(pListQ, "ExportExcel", ct);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var ser = filter.Search;
            int? serNum = searchNumber;
            if (searchNumber > 0)
            {
                var visibleOrders = await access.ApplyAsync(db.OrderHeads.AsNoTracking().Where(o => !o.IsDeleted), "View", ct);
                pListQ = pListQ.Where(s => EF.Functions.Like(s.AgentName, "%" + ser + "%") || EF.Functions.Like(s.Customer, "%" + ser + "%") || s.SerialNumber == serNum || s.CustomerEntity.CustomerCode == serNum ||
                    visibleOrders.Any(order => order.Prefactor == s.Id && order.OrderNumber == searchNumber));
            }
            else
                pListQ = pListQ.Where(s => EF.Functions.Like(s.AgentName, "%" + ser + "%") || EF.Functions.Like(s.Customer, "%" + ser + "%") || s.SerialNumber == serNum || s.CustomerEntity.CustomerCode == serNum);
        }

        if (filter.HasFilter)
        {
            pListQ = pListQ.ApplyFilter(filter, f => f.CustomerId, f => f.DateMiladi, f => f.UserCreatorID);
        }

        if (filter.Type is 5 or 6)
        {
            var visibleFactors = await access.FactorsAsync(db.Factors.AsNoTracking(), "View", ct);
            pListQ = filter.Type == 5
                ? pListQ.Where(f => !visibleFactors.Any(x => x.PfactorID == f.Id))
                : pListQ.Where(f => visibleFactors.Any(x => x.PfactorID == f.Id));
        }
        return pListQ.AsNoTracking();
    }

    public async Task<IList<PreFactor>> GetPreFactorsAsync(QueryFilter filter, bool exportExcel, int searchNumber, CancellationToken ct)
    {
        var query = await ScopedPreFactorListAsync(filter, exportExcel, searchNumber, ct);
        if (!filter.HasFilter) query = query.Take(50);
        return await query.ToListAsync(ct);
    }

    public async Task<CartablePreFactorPage> GetPreFactorPageAsync(QueryFilter filter, bool exportExcel, int searchNumber,
        CartablePreFactorListOptions options, CancellationToken ct)
    {
        var query = await ScopedPreFactorListAsync(filter with { Type = 0 }, exportExcel, searchNumber, ct);
        if (options.Stage is int stage)
            query = query.Where(p => p.Pftype == stage);
        // A pending queue is the intersection of View and exact record approval authority.
        // Never use a role name or a capability flag alone to select pending records.
        var candidates = db.PreFactors.AsNoTracking().Where(p => !p.IsDeleted);
        var pendingSupply = (await access.PreFactorsAsync(candidates.Where(p => p.Pftype == 1), "ApproveTamin", ct)).Select(p => p.Id);
        var pendingSales = (await access.PreFactorsAsync(candidates.Where(p => p.Pftype == 4), "ApproveSales", ct)).Select(p => p.Id);
        var pendingFinancial = (await access.PreFactorsAsync(candidates.Where(p => p.Pftype == 5 && p.AcceptedFinancial != true), "ApproveFinancial", ct)).Select(p => p.Id);
        var pending = query.Where(p => pendingSupply.Contains(p.Id) || pendingSales.Contains(p.Id) || pendingFinancial.Contains(p.Id));

        var selectedStatus = options.ApprovalStatus == 1 ? 1 : -1;
        if (selectedStatus == 1)
            query = pending;
        var total = await query.CountAsync(ct);
        var counts = new Dictionary<int, int> { [selectedStatus] = total };
        if (!exportExcel && selectedStatus != 1)
            counts[1] = await pending.CountAsync(ct);
        const int size = 50;
        var page = Math.Clamp(options.Page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)size)));
        var ordered = query.OrderByDescending(p => p.ModifyDate).ThenByDescending(p => p.CreateDate).ThenBy(p => p.Id);
        var data = exportExcel
            ? await ordered.ToListAsync(ct)
            : await ordered.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new(data, total, page, size) { FilterCounts = counts };
    }

    public async Task<IList<Factor>> GetFactorsAsync(QueryFilter filter, Guid? customerId, bool exportExcel, int searchNumber, CancellationToken ct)
    {
        var query = ApplyFactorSearch(await ScopedFactorsAsync(filter, customerId, exportExcel, ct), filter.Search, searchNumber)
            .OrderByDescending(f => f.DateMiladi).ThenByDescending(f => f.CreateDate).AsQueryable();
        if (!filter.HasFilter && string.IsNullOrWhiteSpace(filter.Search) && string.IsNullOrEmpty(filter.EntityId))
            query = query.Take(50);

        var factors = await query.AsNoTracking().ToListAsync(ct);
        await FillExternalFinancialMappingStateAsync(factors, ct);
        return factors;
    }

    private async Task<IQueryable<Factor>> ScopedFactorsAsync(QueryFilter filter, Guid? customerId, bool exportExcel, CancellationToken ct)
    {
        var query = await access.FactorsAsync(db.Factors.AsNoTracking().AsQueryable(), "View", ct);
        if (exportExcel) query = await access.FactorsAsync(query, "ExportExcel", ct);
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
        QueryFilter filter, Guid? customerId, bool exportExcel, int searchNumber, CancellationToken ct)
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
        QueryFilter filter, Guid? customerId, bool exportExcel, int number,
        IReadOnlyList<CartableExternalInvoiceGroup> groups, CancellationToken ct)
    {
        var factorIds = new HashSet<Guid>();

        var eligible = await ScopedFactorsAsync(filter, customerId, exportExcel, ct);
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
}
