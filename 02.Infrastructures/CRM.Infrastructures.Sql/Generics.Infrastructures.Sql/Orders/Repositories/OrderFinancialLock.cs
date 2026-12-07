#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.Orders.Entities;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.Orders.Repositories;

/// <summary>Financial approval locks production-order writes independently of access grants and workflow stages.</summary>
public static class OrderFinancialLock
{
    public static IQueryable<OrderHead> Unlocked(IQueryable<OrderHead> heads, CRMContextDb db)
    {
        var closed = db.Deals.IgnoreQueryFilters().Where(d => d.FinancialStatus == DealFinancialStausEnum.تایید_شده);
        var parents = db.PreFactors.IgnoreQueryFilters();
        return heads.Where(h => !h.IsDeleted &&
            !closed.Any(d => d.Id == h.DealId) &&
            !parents.Any(p => p.Id == h.Prefactor && closed.Any(d => d.Id == p.DealId)));
    }

    public static async Task<bool> IsClosedAsync(CRMContextDb db, Guid? preFactorId, Guid? dealId, CancellationToken ct)
    {
        var closed = db.Deals.IgnoreQueryFilters().Where(d => d.FinancialStatus == DealFinancialStausEnum.تایید_شده);
        if (dealId.HasValue && await closed.AnyAsync(d => d.Id == dealId.Value, ct)) return true;
        return preFactorId.HasValue && await db.PreFactors.IgnoreQueryFilters().AnyAsync(
            p => p.Id == preFactorId.Value && closed.Any(d => d.Id == p.DealId), ct);
    }
}
