using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public async Task<bool> CanTaxationRecordAsync(string kind, Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty) return false;
        if (kind == "Factor") return await CanAsync("Factor", "View", id, ct);
        if (kind == "Snapshot")
        {
            var factorId = await db.TaxInvoiceSnapshots.Where(row => row.Id == id)
                .Select(row => (Guid?)row.FactorId).SingleOrDefaultAsync(ct);
            return factorId.HasValue && await CanAsync("Factor", "View", factorId.Value, ct);
        }
        if (kind == "Payment")
        {
            var dispatchId = await db.TaxPaymentDispatches.Where(row => row.Id == id)
                .Select(row => (Guid?)row.InvoiceDispatchId).SingleOrDefaultAsync(ct);
            return dispatchId.HasValue && await CanTaxationRecordAsync("Dispatch", dispatchId.Value, ct);
        }
        if (kind != "Dispatch") return false;
        var dispatch = await db.TaxDispatches.AsNoTracking().Where(row => row.Id == id)
            .Select(row => new { row.FactorId, row.ReferencedDispatchId }).SingleOrDefaultAsync(ct);
        if (dispatch == null || !await CanAsync("Factor", "View", dispatch.FactorId, ct)) return false;
        if (!dispatch.ReferencedDispatchId.HasValue) return true;
        var originalFactor = await db.TaxDispatches.Where(row => row.Id == dispatch.ReferencedDispatchId.Value)
            .Select(row => (Guid?)row.FactorId).SingleOrDefaultAsync(ct);
        return originalFactor.HasValue && await CanAsync("Factor", "View", originalFactor.Value, ct);
    }
}
