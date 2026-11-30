#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Orders.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.Checks.Entities;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Transfers.Entities;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Core.Domain.Contracts.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Contacts.Entities;
using CRM.Core.Domain.Contacts.Enum;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Carizos.Entities;
using CRM.Core.Domain.Reports.Entities;
using CRM.Core.Domain.CallRecordings.Entities;
using CRM.Framework.Domain;
using CRM.Infrastructures.Sql;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    private static bool IsWarehouseEntity(string entity) => entity is "Warehouse" or "WarehouseProduct" or "WarehouseTransaction" or "WarehouseVoucher";
    private bool WarehouseEnforced => IsEnforced("Warehouse") || IsEnforced("WarehouseProduct") || IsEnforced("WarehouseTransaction") || IsEnforced("WarehouseVoucher");

    public async Task<bool> CanWarehouseScopeAsync(string entity, string action, Guid warehouseId, CancellationToken ct)
    {
        if (!IsWarehouseEntity(entity) || warehouseId == Guid.Empty) return false;
        var visible = await WarehouseOwnersAsync("Warehouse", "View", ct);
        var entityView = await WarehouseOwnersAsync(entity, "View", ct);
        var actionScope = await WarehouseOwnersAsync(entity, action, ct);
        return await visible.AnyAsync(w => w.Id == warehouseId && entityView.Any(v => v.Id == w.Id) && actionScope.Any(v => v.Id == w.Id), ct);
    }

    // Warehouse scope is shared by its ledger, products and vouchers. A warehouse's
    // creator and assigned employees are its owners; an exclusion wins over inclusion.
    private async Task<IQueryable<Warehouse>> WarehouseOwnersAsync(string entity, string action, CancellationToken ct)
    {
        var query = db.Warehouses.AsNoTracking();

        var owners = await OwnersAsync(entity + "." + action, ct);
        if (owners.AllowedOwnerIds is { Length: 0 }) return query.Where(x => false);
        if (owners.AllowedOwnerIds is { } allowed)
            query = query.Where(x => allowed.Contains(x.UserCreatorID) || x.WarehouseUsers.Any(u => allowed.Contains(u.UserId)));
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            query = query.Where(x => !excluded.Contains(x.UserCreatorID) && !x.WarehouseUsers.Any(u => excluded.Contains(u.UserId)));
        }
        return query;
    }

    private async Task<IQueryable<T>> WarehouseScopeAsync<T>(IQueryable<T> query, string entity, string action, CancellationToken ct) where T : BaseEntity
    {
        var warehouses = await WarehouseOwnersAsync("Warehouse", "View", ct);
        var actionWarehouses = await WarehouseOwnersAsync(entity, action, ct);
        warehouses = warehouses.Where(w => actionWarehouses.Any(a => a.Id == w.Id));
        if (entity == "Warehouse")
        {
            var rows = (IQueryable<Warehouse>)(object)query;
            return (IQueryable<T>)(object)rows.Where(w => warehouses.Any(a => a.Id == w.Id));
        }
        if (entity == "WarehouseProduct")
        {
            var rows = (IQueryable<WarehouseProduct>)(object)query;
            return (IQueryable<T>)(object)rows.Where(p => warehouses.Any(w => w.Id == p.WarehouseId));
        }
        var productWarehouses = await WarehouseOwnersAsync("WarehouseProduct", "View", ct);
        var products = db.WarehouseProducts.AsNoTracking().Where(p => warehouses.Any(w => w.Id == p.WarehouseId) && productWarehouses.Any(w => w.Id == p.WarehouseId));
        if (entity == "WarehouseTransaction")
        {
            var rows = (IQueryable<WarehouseTransaction>)(object)query;
            var voucherWarehouses = await WarehouseOwnersAsync("WarehouseVoucher", "View", ct);
            return (IQueryable<T>)(object)rows.Where(t => products.Any(p => p.Id == t.WarehouseProductId) &&
                (!t.WarehouseVoucherId.HasValue || db.WarehouseVouchers.Any(v => v.Id == t.WarehouseVoucherId.Value && warehouses.Any(w => w.Id == v.WarehouseId) && voucherWarehouses.Any(w => w.Id == v.WarehouseId))));
        }
        var vouchers = (IQueryable<WarehouseVoucher>)(object)query;
        return (IQueryable<T>)(object)vouchers.Where(v => warehouses.Any(w => w.Id == v.WarehouseId) &&
            !v.WarehouseProductVouchers.Any(p => !products.Any(a => a.Id == p.WarehouseProductId && a.WarehouseId == v.WarehouseId)));
    }

}
