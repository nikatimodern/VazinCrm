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

/// <summary>Exact AccessCatalog keys and record ownership, evaluated from the current database.
/// External customer reads remain a separate, person-bound policy; they never grant employee operations.</summary>
public sealed partial class DocumentAccessService(
    IAccessSubject subject, IAccessScopeService scopes,
    CRMContextDb db, UserContextDb users, ISalesDocumentAccess salesDocuments) : IDocumentAccess
{
    private readonly Dictionary<string, Task<DealOwnerAccess>> ownerCache = new(StringComparer.Ordinal);
    private Task<Guid?>? externalPerson;
    private readonly Dictionary<(Type Type, string Permission), object> recordRules = [];

    private async Task<RecordAccessRule<T>> OwnerRuleAsync<T>(string action, CancellationToken ct) where T : BaseEntity
    {
        var permission = typeof(T).Name + "." + action;
        var key = (typeof(T), permission);
        if (recordRules.TryGetValue(key, out var cached)) return (RecordAccessRule<T>)cached;
        var rule = new RecordAccessRule<T>(DocumentOwnerAccessRules.For<T>(await OwnersAsync(permission, ct), action));
        recordRules.Add(key, rule);
        return rule;
    }
    private Task<DealOwnerAccess> OwnersAsync(string permission, CancellationToken ct)
    {
        if (!ownerCache.TryGetValue(permission, out var cached))
            ownerCache[permission] = cached = scopes.GetDocumentOwnerAccessAsync(UserId, permission, ct);
        return cached;
    }

    private string UserId => subject.UserId;
    // All catalog grants are authoritative. Rollout flags never grant access.
    // Retained temporarily for callers that still branch on migration state.
    public bool IsEnforced(string entity) => true;

    public async Task<IQueryable<Customer>> CustomersAsync(IQueryable<Customer> query, string action, CancellationToken ct)
    {
        if (action != "View") query = await CustomerActionAsync(query, "View", ct);
        return await CustomerActionAsync(query, action, ct);
    }

    private async Task<IQueryable<Customer>> CustomerActionAsync(IQueryable<Customer> query, string action, CancellationToken ct)
    {

        var filter = await scopes.GetCustomerOwnerAccessAsync(UserId, "Customer." + action, ct);
        if (filter.AllowedOwnerIds is { Length: 0 }) return query.Where(x => false);
        if (filter.AllowedOwnerIds is { } allowed)
            query = query.Where(x => db.UserCustomers.Any(u => u.CustomerId == x.Id && allowed.Contains(u.UserId)));
        if (filter.ExcludedOwnerIds.Length > 0)
        {
            var excluded = filter.ExcludedOwnerIds;
            query = query.Where(x => !db.UserCustomers.Any(u => u.CustomerId == x.Id && excluded.Contains(u.UserId)));
        }
        return query;
    }

    public async Task<IQueryable<Deal>> DealsAsync(IQueryable<Deal> query, string action, CancellationToken ct)
    {
        if (action != "View") query = await DealActionAsync(query, "View", ct);
        return await DealActionAsync(query, action, ct);
    }

    private async Task<IQueryable<Deal>> DealActionAsync(IQueryable<Deal> query, string action, CancellationToken ct)
    {

        var filter = await scopes.GetDealOwnerAccessAsync(UserId, "Deal." + action, ct);
        if (filter.AllowedOwnerIds is { Length: 0 }) return query.Where(x => false);
        if (filter.AllowedOwnerIds is { } allowed) query = query.Where(x => allowed.Contains(x.UserCreatorID));
        if (filter.ExcludedOwnerIds.Length > 0)
        {
            var excluded = filter.ExcludedOwnerIds;
            query = query.Where(x => !excluded.Contains(x.UserCreatorID));
        }
        return query;
    }

    public async Task<bool> CanCustomerAsync(Guid id, string action, CancellationToken ct)
    {
        var query = await CustomersAsync(db.Customers.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == id), action, ct);
        return await query.AnyAsync(ct);
    }

    public async Task<bool> CanDealAsync(Guid id, string action, CancellationToken ct)
    {
        var query = await DealsAsync(db.Deals.AsNoTracking().Where(x => x.Id == id), action, ct);
        return await query.AnyAsync(ct);
    }

    public async Task<bool> CanChatAsync(Guid id, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(UserId) || !await HasAsync("Chat", "View", ct)) return false;
        return await db.Chats.AsNoTracking().AnyAsync(m => m.Id == id &&
            db.MainChats.Any(c => c.Id == m.MainChatId && (c.FromUserId == UserId || c.ToUserId == UserId)), ct);
    }

    public async Task<bool> HasAsync(string entity, string action, CancellationToken ct)
    {
        if (entity == "Accountancy" && action == "Approve")
        {
            foreach (var permission in AccountancyApprovalAccessRules.Permissions)
                if (await scopes.GetEffectiveScopeAsync(UserId, "Accountancy." + permission.Action, ct) != AccessScopes.All)
                    return false;
            return true;
        }

        return await scopes.GetEffectiveScopeAsync(UserId, entity + "." + action, ct) == AccessScopes.All;
    }

    public async Task<bool> HasAnyAsync(string entity, string action, CancellationToken ct)
    {
        if (entity == "Accountancy" && action == "Approve")
            return await HasAccountancyApprovalAsync(null, ct);

        var owners = await OwnersAsync(entity + "." + action, ct);
        return owners.AllowedOwnerIds is not { Length: 0 };
    }

    // The mixed workspace returns unfiltered cross-document suggestions, totals and mapping user metadata.
    public async Task<bool> CanUseMappingWorkspaceAsync(CancellationToken ct)
    {
        if (!IsEnforced("ExternalSoftware") || !IsEnforced("ExternalMapping")) return false;

        if (!await HasAsync("ExternalSoftware", "View", ct) ||
            !await HasAsync("ExternalMapping", "View", ct)) return false;
        foreach (var entity in new[] { "Customer", "PreFactor", "Factor", "SupplyFactor",
                     "Cash", "BaseCenterCash", "Accountancy", "BankAccount" })
        {
            if (await scopes.GetEffectiveScopeAsync(UserId, entity + ".View", ct) != AccessScopes.All)
                return false;
        }
        return true;
    }

    public async Task<bool> HasDashboardSourceViewAsync(string entity, CancellationToken ct)
    {
        if (entity is "Customer" or "Deal")
            return await scopes.GetEffectiveScopeAsync(UserId, entity + ".View", ct) != AccessScopes.None;
        return IsEnforced(entity) && await HasViewAsync(entity, ct);
    }

    public async Task<IQueryable<T>> ApplyDashboardOwnersAsync<T>(IQueryable<T> query, string action, string ownerProperty, CancellationToken ct)
        where T : class
    {

        if (!CRM.Core.Domain.AccessCatalog.Modules.Dashboard.SupportsScope(action)) return query.Where(x => false);
        var owners = await OwnersAsync("Dashboard." + action, ct);
        if (owners.AllowedOwnerIds is { Length: 0 }) return query.Where(x => false);
        if (owners.AllowedOwnerIds is { } allowed)
            query = query.Where(x => allowed.Contains(EF.Property<string>(x, ownerProperty)));
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            query = query.Where(x => !excluded.Contains(EF.Property<string>(x, ownerProperty)));
        }
        return query;
    }

    public async Task<bool> IsExternalCustomerAsync(CancellationToken ct) => await ExternalPersonAsync(ct) != null;

    private Task<Guid?> ExternalPersonAsync(CancellationToken ct) => externalPerson ??=
        users.Users.AsNoTracking()
            .Where(u => u.Id == UserId && !u.IsEmployee && u.IsCustomer)
            .Select(u => u.PersonId).FirstOrDefaultAsync(ct);

    public async Task<IQueryable<PreFactor>> PreFactorsAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) =>
        query.Where(await salesDocuments.PreFactorFilterAsync(UserId, action, ct));

    public async Task<IQueryable<Factor>> FactorsAsync(IQueryable<Factor> query, string action, CancellationToken ct) =>
        query.Where(await salesDocuments.FactorFilterAsync(UserId, action, ct));

    public Task<bool> AllowsPreFactorAsync(PreFactor row, string action, CancellationToken ct) =>
        salesDocuments.AllowsPreFactorAsync(UserId, row, action, ct);

    public Task<bool> AllowsFactorAsync(Factor row, string action, CancellationToken ct) =>
        salesDocuments.AllowsFactorAsync(UserId, row, action, ct);

    public async Task<IQueryable<Accountancy>> ReceivedChecksAsync(IQueryable<Accountancy> query, CancellationToken ct)
    {

        var owners = await OwnersAsync("Check.View", ct);
        if (owners.AllowedOwnerIds is { Length: 0 }) return query.Where(x => false);
        if (owners.AllowedOwnerIds is { } allowed) query = query.Where(x => allowed.Contains(x.UserCreatorID));
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds;
            query = query.Where(x => !excluded.Contains(x.UserCreatorID));
        }
        return query;
    }

    public async Task<bool> CanChangePreFactorExpertAsync(Guid id, string action, CancellationToken ct)
    {
        if (action is not ("ChangeSalesExpert" or "ChangeSupplyExpert")) return false;
        var allowed = await CanAsync("PreFactor", action, id, ct);
        if (!allowed) return false;
        return await db.PreFactors.AsNoTracking().AnyAsync(p => p.Id == id &&
            (p.Deal == null || p.Deal.FinancialStatus != CRM.Core.Domain.Deals.Enums.DealFinancialStausEnum.تایید_شده), ct);
    }

    public async Task<bool> CanOpenPreFactorExpertEditorAsync(CancellationToken ct) =>
        await HasViewAsync("PreFactor", ct) &&
        (await HasAnyAsync("PreFactor", "ChangeSalesExpert", ct) || await HasAnyAsync("PreFactor", "ChangeSupplyExpert", ct));

    public async Task<bool> CanReassignPreFactorExpertsAsync(Guid id, CancellationToken ct) =>
        await CanChangePreFactorExpertAsync(id, "ChangeSalesExpert", ct) ||
        await CanChangePreFactorExpertAsync(id, "ChangeSupplyExpert", ct);

    public async Task<bool> CanExportExcelAsync(string entity, CancellationToken ct)
    {
        if (entity is not ("PreFactor" or "Factor")) return false;
        return await HasViewAsync(entity, ct) && await HasAnyAsync(entity, "ExportExcel", ct);
    }

    public async Task<bool> CanOpenDepositFinancialAsync(CancellationToken ct) =>
        await HasViewAsync("Accountancy", ct) && await HasAnyAsync("Accountancy", "ExportExternal", ct);

    // External invoices are an independent, unrestricted read grant; Mapping is not an authorization boundary.
    public Task<bool> CanViewExternalInvoicesAsync(CancellationToken ct) => HasAsync("Factor", "ViewExternal", ct);

    public async Task<bool> CanExportDepositAsync(Guid id, CancellationToken ct) =>
        await CanOpenDepositFinancialAsync(ct) && await CanAsync("Accountancy", "ExportExternal", id, ct);

    private Task<CartableAccessState>? cartableAccess;
    public Task<CartableAccessState> GetCartableAccessAsync(CancellationToken ct) =>
        cartableAccess ??= ResolveCartableAccessAsync(ct);

    private async Task<CartableAccessState> ResolveCartableAccessAsync(CancellationToken ct)
    {
        if (!subject.IsAuthenticated)
            return new CartableAccessState();

        async Task<bool> Work(string entity, string action)
        {
            return await scopes.GetEffectiveScopeAsync(UserId, entity + ".View", ct) != AccessScopes.None &&
                   await scopes.GetEffectiveScopeAsync(UserId, entity + "." + action, ct) != AccessScopes.None;
        }
        var canViewAccountancy = await HasViewAsync("Accountancy", ct);
        return new CartableAccessState
        {
            CatalogEnforced = true,
            PreFactor = await scopes.GetEffectiveScopeAsync(UserId, "PreFactor.View", ct) != AccessScopes.None,
            Factor = await scopes.GetEffectiveScopeAsync(UserId, "Factor.View", ct) != AccessScopes.None,
            FinancialPreFactor = await Work("PreFactor", "ApproveFinancial"),
            SupplyPreFactor = await Work("PreFactor", "ApproveTamin"),
            SalesPreFactor = await Work("PreFactor", "ApproveSales"),
            FinancialInvoice = canViewAccountancy && await HasAccountancyApprovalAsync(true, ct),
            SupplyInvoice = canViewAccountancy && await HasAccountancyApprovalAsync(false, ct),
            FinancialRequest = await Work("RequestAmount", "Pay"),
            FinancialDeal = await Work("Deal", "ApproveFinancial"),
            ManagingRequest = await Work("RequestAmount", "Approve"),
            ManagingTransfer = await Work("Transfer", "Approve")
        };
    }

    public async Task<bool> HasViewAsync(string entity, CancellationToken ct)
    {

        return await scopes.GetEffectiveScopeAsync(UserId, entity + ".View", ct) != AccessScopes.None ||
               ((entity is "PreFactor" or "Factor") && await ExternalPersonAsync(ct) != null);
    }
}
