#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Framework.Domain;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal sealed class WarehouseRecordPolicy<T>(AccessPolicyContext context,
    Func<IQueryable<T>, string, CancellationToken, Task<IQueryable<T>>> filter)
    : RelatedEntityPolicy<T>(context) where T : BaseEntity
{
    protected override Task<IQueryable<T>> ApplyActionAsync(IQueryable<T> query, string action, CancellationToken ct) => filter(query, action, ct);
}

internal sealed class WarehouseEntityPolicies(AccessPolicyContext context, EntityPolicyRegistry policies)
{
    public async Task<bool> CanScopeAsync(string entity, string action, Guid warehouseId, CancellationToken ct)
    {
        if (warehouseId == Guid.Empty || !policies.IsWarehousePolicy(entity)) return false;
        var visible = await OwnersAsync("Warehouse", "View", ct);
        var entityView = await OwnersAsync(entity, "View", ct);
        var operation = await OwnersAsync(entity, action, ct);
        return await visible.AnyAsync(row => row.Id == warehouseId && entityView.Any(view => view.Id == row.Id) &&
            operation.Any(allowed => allowed.Id == row.Id), ct);
    }
    private async Task<IQueryable<Warehouse>> OwnersAsync(string entity, string action, CancellationToken ct)
    {
        var query = context.Database.Warehouses.AsNoTracking();
        var owners = await policies.OwnersAsync(entity + "." + action, ct);
        if (owners.AllowedOwnerIds is { } allowed)
            query = query.Where(row => allowed.Contains(row.UserCreatorID) || row.WarehouseUsers.Any(user => allowed.Contains(user.UserId)));
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            query = query.Where(row => !excluded.Contains(row.UserCreatorID) && !row.WarehouseUsers.Any(user => excluded.Contains(user.UserId)));
        }
        return query;
    }
    private async Task<IQueryable<Warehouse>> VisibleWarehousesAsync(string entity, string action, CancellationToken ct)
    {
        var visible = await OwnersAsync("Warehouse", "View", ct);
        var operation = await OwnersAsync(entity, action, ct);
        return visible.Where(row => operation.Any(allowed => allowed.Id == row.Id));
    }
    private async Task<IQueryable<WarehouseProduct>> VisibleProductsAsync(IQueryable<Warehouse> warehouses, CancellationToken ct)
    {
        var productWarehouses = await OwnersAsync("WarehouseProduct", "View", ct);
        return context.Database.WarehouseProducts.AsNoTracking().Where(row => warehouses.Any(warehouse => warehouse.Id == row.WarehouseId) &&
            productWarehouses.Any(warehouse => warehouse.Id == row.WarehouseId));
    }
    public async Task<IQueryable<Warehouse>> WarehousesAsync(IQueryable<Warehouse> query, string action, CancellationToken ct)
    {
        var warehouses = await VisibleWarehousesAsync("Warehouse", action, ct);
        return query.Where(row => warehouses.Any(allowed => allowed.Id == row.Id));
    }
    public async Task<IQueryable<WarehouseProduct>> ProductsAsync(IQueryable<WarehouseProduct> query, string action, CancellationToken ct)
    {
        var warehouses = await VisibleWarehousesAsync("WarehouseProduct", action, ct);
        return query.Where(row => warehouses.Any(allowed => allowed.Id == row.WarehouseId));
    }
    public async Task<IQueryable<WarehouseTransaction>> TransactionsAsync(IQueryable<WarehouseTransaction> query, string action, CancellationToken ct)
    {
        var warehouses = await VisibleWarehousesAsync("WarehouseTransaction", action, ct);
        var products = await VisibleProductsAsync(warehouses, ct);
        var voucherWarehouses = await OwnersAsync("WarehouseVoucher", "View", ct);
        return query.Where(row => products.Any(product => product.Id == row.WarehouseProductId) &&
            (!row.WarehouseVoucherId.HasValue || context.Database.WarehouseVouchers.Any(voucher => voucher.Id == row.WarehouseVoucherId.Value &&
                warehouses.Any(allowed => allowed.Id == voucher.WarehouseId) && voucherWarehouses.Any(allowed => allowed.Id == voucher.WarehouseId))));
    }
    public async Task<IQueryable<WarehouseVoucher>> VouchersAsync(IQueryable<WarehouseVoucher> query, string action, CancellationToken ct)
    {
        var warehouses = await VisibleWarehousesAsync("WarehouseVoucher", action, ct);
        var products = await VisibleProductsAsync(warehouses, ct);
        return query.Where(row => warehouses.Any(allowed => allowed.Id == row.WarehouseId) &&
            !row.WarehouseProductVouchers.Any(product => !products.Any(allowed => allowed.Id == product.WarehouseProductId && allowed.WarehouseId == row.WarehouseId)));
    }
}
