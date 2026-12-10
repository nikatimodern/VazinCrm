#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.ExternalSoftwares;
using CRM.Core.Domain.ExternalSoftwares.Enums;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Repositories;
using CRM.Core.Domain.PreFactors.Rules;
using CRM.Core.Domain.Sepidar.Invoices.Entities;
using CRM.Core.Domain.Supplies.Enums;
using CRM.Infrastructures.Sql.Accountancies.QueryExtensions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CRM.Infrastructures.Sql.PreFactors.Repositories;

public sealed class PreFactorCardReadRepository(
    CRMContextDb db, IDocumentAccess access, Sepidar1ContextDb first, Sepidar2ContextDb second)
    : IPreFactorCardReadRepository
{
    private sealed record Parent(Guid Id, int Serial, DateTime Created, decimal FinalAmount, bool Deleted, bool DealFinanciallyApproved);
    private sealed record ExternalSummary(int Count, int? FirstDirectCount, bool Incomplete);

    public async Task<IReadOnlyDictionary<Guid, PreFactorCardDetails>> GetAsync(
        IReadOnlyCollection<Guid> ids, bool includeExternal, CancellationToken ct, bool includeDeleted = false)
    {
        var result = new Dictionary<Guid, PreFactorCardDetails>();
        if (ids.Count == 0) return result;
        var viewStatements = await access.HasViewAsync("Accountancy", ct);
        var viewSupply = await access.HasViewAsync("Supply", ct);
        var viewOrders = await access.HasViewAsync("OrderHead", ct);
        var viewAttachments = await access.HasViewAsync("Attachment", ct) && !await access.IsExternalCustomerAsync(ct);
        var transferActions = new List<string>();
        foreach (var action in new[] { "ExportExternal", "EditExternal", "SynchronizeExternal", "DeleteExternal" })
            if (await access.HasAnyAsync("PreFactor", action, ct)) transferActions.Add(action);
        var viewExternal = includeExternal && await access.CanViewExternalInvoicesAsync(ct);

        var closedDeals = db.Deals.AsNoTracking()
            .Where(d => !d.IsDeleted && d.FinancialStatus == DealFinancialStausEnum.تایید_شده);
        // Only the explicit deleted-card selection may load a deleted pre-factor.
        var preFactors = db.PreFactors.AsNoTracking();
        if (includeDeleted) preFactors = preFactors.IgnoreQueryFilters().Where(p => p.IsDeleted);
        // Bound parameter counts and result size; query count depends on pages/connectors, never individual cards.
        foreach (var page in ids.Where(id => id != Guid.Empty).Distinct().Chunk(500))
        {
            var parents = await (await access.PreFactorsAsync(preFactors
                    .Where(p => page.Contains(p.Id)), "View", ct))
                .Select(p => new Parent(p.Id, p.SerialNumber, p.CreateDate, p.PaymentAmount, p.IsDeleted,
                    closedDeals.Any(d => d.Id == p.DealId)))
                .ToListAsync(ct);
            if (parents.Count == 0) continue;
            var visibleIds = parents.Select(p => p.Id).ToArray();

            // Monetary aggregates are authorized by PreFactor.View, not the Accountancy owner scope.
            var payments = await db.Accountancies.AsNoTracking().ForPreFactor()
                .Where(row => !row.IsDeleted && row.pfid.HasValue && visibleIds.Contains(row.pfid.Value))
                .Select(PreFactorPaymentRules.Contribution)
                .GroupBy(row => row.PreFactorId)
                .Select(g => new
                {
                    Id = g.Key!.Value,
                    Paid = g.Sum(row => row.IsReturn ? -row.Amount : row.Amount),
                    Count = g.Count(),
                    Deposits = g.Count(row => !row.IsReturn),
                    Rejected = g.Count(row => row.Status == AccStatusEnum.رد_شده),
                    Approved = g.Count(row => row.Status == AccStatusEnum.تایید_شده)
                }).ToDictionaryAsync(x => x.Id, ct);

            // The button summarizes exactly the active statements allowed in the related list.
            // Keep the all-row payment totals and approval invariant independent of child View.
            var visibleStatements = new Dictionary<Guid, (int Count, PreFactorStatementState State)>();
            if (viewStatements)
            {
                var statementRows = await access.ApplyPreFactorRelatedViewAsync(db.Accountancies.AsNoTracking()
                    .Where(row => !row.IsDeleted && row.pfid.HasValue && visibleIds.Contains(row.pfid.Value)), ct);
                var summaries = await statementRows.GroupBy(row => row.pfid!.Value)
                    .Select(g => new
                    {
                        Id = g.Key,
                        Count = g.Count(),
                        Rejected = g.Count(row => row.Status == AccStatusEnum.رد_شده),
                        Approved = g.Count(row => row.Status == AccStatusEnum.تایید_شده)
                    }).ToListAsync(ct);
                foreach (var summary in summaries)
                    visibleStatements[summary.Id] = (summary.Count, StatementState(summary.Count, summary.Approved, summary.Rejected));
            }

            var supplies = viewSupply
                ? await ReadSuppliesAsync(parents.Where(p => !p.Deleted).Select(p => p.Id).ToArray(), ct)
                : new Dictionary<Guid, PreFactorSupplySummary>();
            var orders = viewOrders ? await ReadOrdersAsync(visibleIds, ct) : new Dictionary<Guid, int[]>();
            var attachmentCounts = viewAttachments ? await ReadAttachmentCountsAsync(visibleIds, ct) : new Dictionary<Guid, int>();
            var transferCounts = transferActions.Count > 0 ? await ReadTransferCountsAsync(visibleIds, transferActions, ct) : new Dictionary<Guid, int>();

            var visibleFactors = await access.FactorsAsync(db.Factors.AsNoTracking()
                .Where(f => !f.IsDeleted && visibleIds.Contains(f.PfactorID)), "View", ct);
            var factors = await visibleFactors.GroupBy(f => f.PfactorID)
                .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
            var external = viewExternal
                ? await ReadExternalAsync(parents, visibleFactors, ct)
                : new Dictionary<Guid, ExternalSummary>();

            foreach (var parent in parents)
            {
                payments.TryGetValue(parent.Id, out var payment);
                var state = StatementState(payment?.Count ?? 0, payment?.Approved ?? 0, payment?.Rejected ?? 0);
                var visibleStatement = visibleStatements.GetValueOrDefault(parent.Id);
                external.TryGetValue(parent.Id, out var externalSummary);
                result[parent.Id] = new(
                    parent.FinalAmount, payment?.Paid ?? 0m, payment?.Count ?? 0, state,
                    supplies.GetValueOrDefault(parent.Id), orders.GetValueOrDefault(parent.Id) ?? [],
                    factors.GetValueOrDefault(parent.Id), externalSummary?.Count ?? 0,
                    externalSummary?.FirstDirectCount, externalSummary?.Incomplete == true) {
                    DealFinanciallyApproved = parent.DealFinanciallyApproved,
                    VisibleStatementCount = visibleStatement.Count,
                    VisibleStatementState = visibleStatement.State,
                    DepositCount = payment?.Deposits ?? 0,
                    AttachmentCount = attachmentCounts.GetValueOrDefault(parent.Id),
                    ExternalTransferCount = transferCounts.GetValueOrDefault(parent.Id)
                };
            }
        }
        return result;
    }

    private static PreFactorStatementState StatementState(int count, int approved, int rejected) =>
        count == 0 ? PreFactorStatementState.Empty
        : rejected > 0 ? PreFactorStatementState.Rejected
        : approved == count ? PreFactorStatementState.Approved : PreFactorStatementState.Pending;

    private async Task<Dictionary<Guid, int>> ReadAttachmentCountsAsync(Guid[] ids, CancellationToken ct)
    {
        var visible = await access.ApplyAsync(db.Attachments.AsNoTracking().Where(file => !file.IsDeleted &&
            file.Id != Guid.Empty && file.EntityId.HasValue && ids.Contains(file.EntityId.Value) &&
            file._AttachType == _AttachType.AcceptedCusPreFactor), "View", ct);
        return await visible.GroupBy(file => file.EntityId!.Value)
            .Select(group => new { ParentId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.ParentId, row => row.Count, ct);
    }

    private async Task<Dictionary<Guid, int>> ReadTransferCountsAsync(Guid[] ids, IReadOnlyList<string> actions, CancellationToken ct)
    {
        var permitted = new HashSet<Guid>();
        foreach (var action in actions)
            permitted.UnionWith(await access.AllowedIdsAsync("PreFactor", action, ids, ct));
        if (permitted.Count == 0) return [];
        return await db.ExternalMappings.AsNoTracking().Where(mapping => mapping.EntityName == nameof(PreFactor) &&
            mapping.MapType == ExternalMappingTypeEnum.پیش_فاکتور && permitted.Contains(mapping.EntityId) &&
            mapping.ExEntityId != null && !mapping.ExEntityId.StartsWith("pending:"))
            .GroupBy(mapping => mapping.EntityId).Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Id, row => row.Count, ct);
    }

    private async Task<Dictionary<Guid, PreFactorSupplySummary>> ReadSuppliesAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var supplies = await access.ApplyPreFactorRelatedViewAsync(db.Supplies.AsNoTracking()
            .Where(s => !s.IsDeleted && ids.Contains(s.PfId)), ct);
        var totals = await supplies.GroupBy(s => s.PfId)
            .Select(g => new { Id = g.Key, Count = g.Count(), Total = g.Sum(s => s.TotalAmount) })
            .ToDictionaryAsync(x => x.Id, ct);
        var items = db.PreFactorItems.AsNoTracking().Where(p => !p.IsDeleted && ids.Contains(p.PrefactorId));
        var required = await items.GroupBy(p => p.PrefactorId)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        // Only a production-cost row attached to a real item of the same pre-factor covers an item.
        var coveredItems = (from supply in supplies
            where supply.SupplyType == SupplyTypeEnum.هزینه_تولید && supply.PfItemId.HasValue
            join item in items on new { supply.PfId, ItemId = supply.PfItemId.Value }
                equals new { PfId = item.PrefactorId, ItemId = item.Id }
            select new { supply.PfId, ItemId = item.Id }).Distinct();
        var covered = await coveredItems.GroupBy(p => p.PfId)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        return ids.ToDictionary(id => id, id =>
        {
            totals.TryGetValue(id, out var total);
            return new PreFactorSupplySummary(total?.Total ?? 0m, required.GetValueOrDefault(id),
                covered.GetValueOrDefault(id), total?.Count ?? 0);
        });
    }

    private async Task<Dictionary<Guid, int[]>> ReadOrdersAsync(Guid[] ids, CancellationToken ct)
    {
        var orders = await (await access.ApplyPreFactorRelatedViewAsync(db.OrderHeads.AsNoTracking()
                .Where(o => !o.IsDeleted && o.Prefactor.HasValue && ids.Contains(o.Prefactor.Value)), ct))
            .Select(o => new { Id = o.Prefactor!.Value, o.OrderNumber })
            .Distinct().OrderBy(o => o.OrderNumber).ToListAsync(ct);
        return orders.GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.Select(o => o.OrderNumber).ToArray());
    }

    private async Task<Dictionary<Guid, ExternalSummary>> ReadExternalAsync(
        IReadOnlyList<Parent> parents, IQueryable<Factor> visibleFactors, CancellationToken ct)
    {
        var softwares = await db.ExternalSoftwares.AsNoTracking().Where(s => s.SoftwareType == SoftwareTypeEnum.حسابداری)
            .Select(s => s.Id).ToListAsync(ct);
        if (softwares.Count == 0)
            return parents.ToDictionary(p => p.Id, _ => new ExternalSummary(0, null, false));
        var mappings = await (from mapping in db.ExternalMappings.AsNoTracking()
            join factor in visibleFactors on mapping.EntityId equals factor.Id
            where mapping.EntityName == nameof(Factor) && mapping.MapType == ExternalMappingTypeEnum.فاکتور &&
                  mapping.ExEntityName == nameof(Invoice)
            select new { factor.PfactorID, mapping.ExternalSoftwareId, mapping.ExEntityId }).ToListAsync(ct);
        var serials = parents.Select(p => p.Serial).Distinct().ToArray();
        var bySerial = parents.ToLookup(p => p.Serial);
        var totals = parents.ToDictionary(p => p.Id, _ => 0);
        var firstDirect = new Dictionary<Guid, int>();
        var incomplete = false;
        var firstAvailable = false;
        foreach (var software in softwares)
        {
            SepidarContextDbBase? context = software == ExternalSoftwareIds.Sepidar1SoftwareId ? first
                : software == ExternalSoftwareIds.Sepidar2SoftwareId ? second : null;
            if (context == null) { incomplete = true; continue; }

            try
            {
                var links = mappings.Where(m => m.ExternalSoftwareId == software)
                    .Select(m => (m.PfactorID, InvoiceId: int.TryParse(m.ExEntityId, NumberStyles.None,
                        CultureInfo.InvariantCulture, out var id) ? id : 0))
                    .Where(m => m.InvoiceId > 0).ToLookup(m => m.InvoiceId);
                var hits = parents.ToDictionary(p => p.Id, _ => new HashSet<int>());
                // The normal card page has few mapped invoices. Read quotation
                // matches and those explicit invoice IDs in one external round trip.
                // Large mapping sets retain the bounded secondary batches.
                var mappedIds = links.Select(group => group.Key).ToArray();
                var invoiceQuery = context.vwInvoice.AsNoTracking();
                var combine = mappedIds.Length is > 0 and <= 350;
                var direct = await (combine
                    ? invoiceQuery.Where(x => (x.QuotationNumber.HasValue && serials.Contains(x.QuotationNumber.Value)) ||
                        mappedIds.Contains(x.InvoiceId))
                    : invoiceQuery.Where(x => x.QuotationNumber.HasValue && serials.Contains(x.QuotationNumber.Value)))
                    .Select(x => new { x.InvoiceId, x.QuotationNumber, x.CreationDate }).ToListAsync(ct);
                foreach (var invoice in direct.Where(x => x.QuotationNumber.HasValue))
                    foreach (var parent in bySerial[invoice.QuotationNumber!.Value])
                    {
                        // Same creation-date safeguard as the old quotation-count projection.
                        if (!invoice.CreationDate.HasValue || invoice.CreationDate.Value < parent.Created) continue;
                        if (hits[parent.Id].Add(invoice.InvoiceId) && software == ExternalSoftwareIds.Sepidar1SoftwareId)
                            firstDirect[parent.Id] = firstDirect.GetValueOrDefault(parent.Id) + 1;
                    }

                var directIds = direct.Select(x => x.InvoiceId).ToHashSet();
                foreach (var id in directIds)
                    foreach (var link in links[id]) hits[link.PfactorID].Add(id);
                foreach (var batch in (combine ? Array.Empty<int>() : mappedIds.Where(id => !directIds.Contains(id))).Chunk(350))
                {
                    var existing = await context.vwInvoice.AsNoTracking().Where(x => batch.Contains(x.InvoiceId))
                        .Select(x => x.InvoiceId).ToListAsync(ct);
                    foreach (var id in existing)
                        foreach (var link in links[id]) hits[link.PfactorID].Add(id);
                }
                foreach (var (parentId, matches) in hits) totals[parentId] += matches.Count;
                if (software == ExternalSoftwareIds.Sepidar1SoftwareId) firstAvailable = true;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested &&
                ex is SqlException or TimeoutException or RetryLimitExceededException)
            {
                incomplete = true;
            }
        }
        return parents.ToDictionary(p => p.Id, p => new ExternalSummary(totals[p.Id],
            firstAvailable ? firstDirect.GetValueOrDefault(p.Id) : null, incomplete));
    }
}
