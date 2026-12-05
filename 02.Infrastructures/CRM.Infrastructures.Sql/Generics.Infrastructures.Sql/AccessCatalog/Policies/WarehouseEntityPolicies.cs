#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Framework.Domain;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal sealed class WarehouseRecordPolicy<T>(AccessPolicyContext context,
    Func<IQueryable<T>, string, CancellationToken, Task<IQueryable<T>>> filter,
    IReadOnlyList<PermissionKey>? relatedViews = null,
    Func<T, string, CancellationToken, Task<bool>>? proposedScope = null)
    : RelatedEntityPolicy<T>(context) where T : BaseEntity
{
    internal override Task<bool> AllowsProposedScopeAsync(T row, string action, CancellationToken ct) =>
        proposedScope?.Invoke(row, action, ct) ?? Task.FromResult(false);

    public override IReadOnlyList<PermissionKey> RelatedViews => relatedViews ?? [];
    protected override Task<IQueryable<T>> ApplyActionAsync(IQueryable<T> query, string action, CancellationToken ct) => filter(query, action, ct);
}

internal sealed class WarehouseEntityPolicies(AccessPolicyContext context, EntityPolicyRegistry policies)
{
    public async Task<bool> CanScopeAsync(string entity, string action, Guid warehouseId, CancellationToken ct)
    {
        if (warehouseId == Guid.Empty || !policies.IsWarehousePolicy(entity)) return false;
        if (entity == "Warehouse") return await policies.CanAsync(entity, action, warehouseId, ct);
        var visible = await VisibleWarehousesAsync(ct);
        var entityView = await DestinationWarehousesAsync(entity, "View", ct);
        var operation = action == "View" ? entityView : await DestinationWarehousesAsync(entity, action, ct);
        return await visible.AnyAsync(row => row.Id == warehouseId && entityView.Any(view => view.Id == row.Id) &&
            operation.Any(allowed => allowed.Id == row.Id), ct);
    }
    private async Task<IQueryable<Warehouse>> OwnersAsync(string entity, string action, CancellationToken ct)
        => ApplyOwners(await policies.OwnersAsync(entity + "." + action, ct));

    private async Task<IQueryable<Warehouse>> DestinationWarehousesAsync(string entity, string action, CancellationToken ct)
    {
        IQueryable<Warehouse>? result = null;
        foreach (var owners in await policies.DestinationOwnersAsync(entity, action, ct))
        {
            var branch = ApplyOwners(owners);
            result = result == null ? branch : result.Union(branch);
        }
        return result ?? context.Database.Warehouses.Where(row => false);
    }

    private IQueryable<Warehouse> ApplyOwners(CRM.Core.Domain.AccessCatalog.Repositories.DealOwnerAccess owners)
    {
        var query = context.Database.Warehouses.AsNoTracking();
        if (owners.AllowedOwnerIds is { } allowed)
            query = query.Where(row => allowed.Contains(row.UserCreatorID) || row.WarehouseUsers.Any(user => allowed.Contains(user.UserId)));
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            query = query.Where(row => !excluded.Contains(row.UserCreatorID) && !row.WarehouseUsers.Any(user => excluded.Contains(user.UserId)));
        }
        return query;
    }
    private Task<IQueryable<Warehouse>> VisibleWarehousesAsync(CancellationToken ct) =>
        policies.ApplyRelatedAsync(context.Database.Warehouses.AsNoTracking(), "View", ct);

    private async Task<IQueryable<Warehouse>> ScopedWarehousesAsync(string entity, string action, CancellationToken ct)
    {
        var visible = await VisibleWarehousesAsync(ct);
        var operation = await OwnersAsync(entity, action, ct);
        return visible.Where(row => operation.Any(allowed => allowed.Id == row.Id));
    }
    private Task<IQueryable<WarehouseProduct>> VisibleProductsAsync(IQueryable<Warehouse> warehouses, CancellationToken ct) =>
        policies.ApplyRelatedAsync(context.Database.WarehouseProducts.AsNoTracking().Where(row =>
            warehouses.Any(warehouse => warehouse.Id == row.WarehouseId)), "View", ct);
    public async Task<IQueryable<Warehouse>> WarehousesAsync(IQueryable<Warehouse> query, string action, CancellationToken ct)
    {
        var warehouses = action == "View" ? await OwnersAsync("Warehouse", action, ct) :
            await ScopedWarehousesAsync("Warehouse", action, ct);
        return query.Where(row => warehouses.Any(allowed => allowed.Id == row.Id));
    }
    public async Task<IQueryable<WarehouseProduct>> ProductsAsync(IQueryable<WarehouseProduct> query, string action, CancellationToken ct)
    {
        var warehouses = await ScopedWarehousesAsync("WarehouseProduct", action, ct);
        return query.Where(row => warehouses.Any(allowed => allowed.Id == row.WarehouseId));
    }
    public async Task<IQueryable<WarehouseTransaction>> TransactionsAsync(IQueryable<WarehouseTransaction> query, string action, CancellationToken ct)
    {
        var warehouses = await ScopedWarehousesAsync("WarehouseTransaction", action, ct);
        var products = await VisibleProductsAsync(warehouses, ct);
        var vouchers = await policies.ApplyRelatedAsync(context.Database.WarehouseVouchers.AsNoTracking().Where(voucher =>
            warehouses.Any(allowed => allowed.Id == voucher.WarehouseId)), "View", ct);
        return query.Where(row => products.Any(product => product.Id == row.WarehouseProductId) &&
            (!row.WarehouseVoucherId.HasValue || vouchers.Any(voucher => voucher.Id == row.WarehouseVoucherId.Value)));
    }
    public async Task<bool> ProposedProductAsync(WarehouseProduct row, string action, CancellationToken ct) =>
        await (await ScopedWarehousesAsync(nameof(WarehouseProduct), action, ct)).AnyAsync(warehouse => warehouse.Id == row.WarehouseId, ct);

    public async Task<bool> ProposedTransactionAsync(WarehouseTransaction row, string action, CancellationToken ct)
    {
        var warehouses = await ScopedWarehousesAsync(nameof(WarehouseTransaction), action, ct);
        var products = (await VisibleProductsAsync(warehouses, ct)).Where(product => product.Id == row.WarehouseProductId);
        if (row.WarehouseVoucherId is Guid voucherId)
        {
            var vouchers = await policies.ApplyRelatedAsync(
                context.Database.WarehouseVouchers.AsNoTracking().Where(voucher => voucher.Id == voucherId), "View", ct);
            products = products.Where(product => vouchers.Any(voucher => voucher.WarehouseId == product.WarehouseId &&
                voucher.WarehouseProductVouchers.Any(item => item.WarehouseProductId == product.Id)));
        }

        return await products.AnyAsync(ct);
    }

    public async Task<bool> ProposedVoucherAsync(WarehouseVoucher row, string action, CancellationToken ct)
    {
        var warehouses = (await ScopedWarehousesAsync(nameof(WarehouseVoucher), action, ct))
            .Where(warehouse => warehouse.Id == row.WarehouseId);
        var ids = row.WarehouseProductVouchers.Select(product => product.WarehouseProductId).Distinct().ToArray();
        if (ids.Length == 0) return false;
        var products = await VisibleProductsAsync(warehouses, ct);
        return await products.CountAsync(product => ids.Contains(product.Id), ct) == ids.Length;
    }

    public async Task<IQueryable<WarehouseVoucher>> VouchersAsync(IQueryable<WarehouseVoucher> query, string action, CancellationToken ct)
    {
        var warehouses = await ScopedWarehousesAsync("WarehouseVoucher", action, ct);
        var products = await VisibleProductsAsync(warehouses, ct);
        return query.Where(row => warehouses.Any(allowed => allowed.Id == row.WarehouseId) &&
            !row.WarehouseProductVouchers.Any(product => !products.Any(allowed => allowed.Id == product.WarehouseProductId && allowed.WarehouseId == row.WarehouseId)));
    }
}
