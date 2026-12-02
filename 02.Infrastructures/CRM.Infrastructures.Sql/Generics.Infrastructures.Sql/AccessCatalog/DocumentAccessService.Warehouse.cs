using System;
using System.Threading;
using System.Threading.Tasks;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public Task<bool> CanWarehouseScopeAsync(string entity, string action, Guid warehouseId, CancellationToken ct) =>
        policies.Warehouses.CanScopeAsync(entity, action, warehouseId, ct);
}
