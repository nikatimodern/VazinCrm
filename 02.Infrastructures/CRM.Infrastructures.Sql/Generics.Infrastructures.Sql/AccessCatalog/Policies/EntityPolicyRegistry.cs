#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
using CRM.Core.Domain.Contracts.Entities;
using CRM.Core.Domain.CallRecordings.Entities;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Framework.Domain;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

/// <summary>Explicit composition of reviewed policies. Unknown entities/types always deny.</summary>
internal sealed class EntityPolicyRegistry
{
    private readonly Dictionary<string, IEntityAccessPolicy> entities = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, object> records = [];
    private readonly HashSet<string> warehouseEntities = new(StringComparer.Ordinal);
    private readonly HashSet<string> excelEntities = new(StringComparer.Ordinal);
    public AccountancyEntityPolicy Accountancy { get; }
    public PreFactorEntityPolicy PreFactors { get; }
    public WarehouseEntityPolicies Warehouses { get; }
    public IReadOnlyCollection<string> Entities => entities.Keys;

    public EntityPolicyRegistry(AccessPolicyContext context, ISalesDocumentAccess sales)
    {
        Register(new CustomerEntityPolicy(context));
        Register(new DealEntityPolicy(context));
        PreFactors = new PreFactorEntityPolicy(context, sales);
        Register(PreFactors, excel: true);
        Register(new FactorEntityPolicy(context, sales), excel: true);
        Register(new ExpressionEntityPolicy<OrderHead>(context, OrderHeadAccessRules.For));
        Register(new SupplyEntityPolicy(context));
        Register(new EntityAccessPolicy<SupplyFactor>(context));
        Accountancy = new AccountancyEntityPolicy(context);
        Register(Accountancy);
        Register(new ExpressionEntityPolicy<RequestAmount>(context, RequestAmountAccessRules.For));
        Register(new EntityAccessPolicy<Payment>(context));
        Register(new EntityAccessPolicy<BankAccount>(context));
        Register(new EntityAccessPolicy<Checkbook>(context));
        Register(new EntityAccessPolicy<Check>(context));
        Register(new EntityAccessPolicy<Transfer>(context));
        Register(new ExpressionEntityPolicy<Cashier>(context, CashierAccessRules.For));
        Register(new EntityAccessPolicy<Cash>(context));
        Register(new EntityAccessPolicy<BaseCash>(context));
        Register(new EntityAccessPolicy<BaseCenterCash>(context));
        Register(new EntityAccessPolicy<CashGroup>(context));
        Register(new EntityAccessPolicy<Contract>(context));
        Register(new AgentEntityPolicy(context, this));
        Register(new ContactEntityPolicy(context, this));
        Register(new ReportEntityPolicy(context, this));
        Register(new CarizoEntityPolicy(context, this));
        Register(new ExpressionEntityPolicy<CallRecording>(context, CallRecordingAccessRules.For, queryRows: true));

        Warehouses = new WarehouseEntityPolicies(context, this);
        Register(new WarehouseRecordPolicy<Warehouse>(context, Warehouses.WarehousesAsync), warehouse: true);
        Register(new WarehouseRecordPolicy<WarehouseProduct>(context, Warehouses.ProductsAsync), warehouse: true);
        Register(new WarehouseRecordPolicy<WarehouseTransaction>(context, Warehouses.TransactionsAsync), warehouse: true);
        Register(new WarehouseRecordPolicy<WarehouseVoucher>(context, Warehouses.VouchersAsync), warehouse: true);

        foreach (var entity in new[] { "ASetting", "Company", "BaseItem", "BaseDescription", "Product", "ProductGroup",
            "ProductAmount", "QualityControl", "QualityControlQuestion", "ReleaseNote", "LogSystem", "SystemWarning",
            "ExternalSoftware", "ExternalMapping", "SentSms", "ReceivedSms", "Chat", "Email" })
            entities.Add(entity, new CatalogOnlyPolicy(context, entity));
        entities.Add("Dashboard", new DashboardEntityPolicy(context, this));
    }
    private void Register<T>(EntityAccessPolicy<T> policy, bool warehouse = false, bool excel = false) where T : BaseEntity
    {
        entities.Add(policy.Entity, policy);
        records.Add(typeof(T), policy);
        if (warehouse) warehouseEntities.Add(policy.Entity);
        if (excel) excelEntities.Add(policy.Entity);
    }
    public bool IsWarehousePolicy(string entity) => warehouseEntities.Contains(entity);
    public bool SupportsExcelExport(string entity) => excelEntities.Contains(entity);
    public Task<bool> HasAsync(string entity, string action, CancellationToken ct) =>
        entities.TryGetValue(entity, out var policy) ? policy.HasAsync(action, ct) : Task.FromResult(false);
    public Task<bool> HasAnyAsync(string entity, string action, CancellationToken ct) =>
        entities.TryGetValue(entity, out var policy) ? policy.HasAnyAsync(action, ct) : Task.FromResult(false);
    public Task<bool> HasViewAsync(string entity, CancellationToken ct) =>
        entities.TryGetValue(entity, out var policy) ? policy.HasViewAsync(ct) : Task.FromResult(false);
    public Task<bool> HasCapabilityAsync(string entity, string action, CancellationToken ct) =>
        entities.TryGetValue(entity, out var policy) ? policy.HasCapabilityAsync(action, ct) : Task.FromResult(false);
    public Task<bool> CanAsync(string entity, string action, Guid id, CancellationToken ct) =>
        id != Guid.Empty && entities.TryGetValue(entity, out var policy) ? policy.CanAsync(action, id, ct) : Task.FromResult(false);
    public Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity =>
        records.TryGetValue(typeof(T), out var policy) ? ((EntityAccessPolicy<T>)policy).ApplyAsync(query, action, ct) :
            Task.FromResult(query.Where(row => false));
    public Task<bool> AllowsAsync<T>(T row, string action, CancellationToken ct) where T : BaseEntity =>
        records.TryGetValue(typeof(T), out var policy) ? ((EntityAccessPolicy<T>)policy).AllowsAsync(row, action, ct) : Task.FromResult(false);
    public Task<DealOwnerAccess> OwnersAsync(string permission, CancellationToken ct)
    {
        var dot = permission.IndexOf('.');
        return dot > 0 && entities.TryGetValue(permission[..dot], out var policy)
            ? policy.OwnersAsync(permission[(dot + 1)..], ct) : Task.FromResult(new DealOwnerAccess([], []));
    }
}
