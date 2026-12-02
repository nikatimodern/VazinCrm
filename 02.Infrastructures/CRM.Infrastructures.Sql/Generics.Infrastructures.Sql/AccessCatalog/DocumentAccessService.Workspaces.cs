#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    // Reading defaults for a document form does not grant access to template administration.
    public async Task<bool> CanReadDescriptionDefaultsAsync(string entity, Guid? documentId, CancellationToken ct)
    {
        if (entity is not ("PreFactor" or "Factor") || documentId == Guid.Empty) return false;
        return documentId.HasValue
            ? await CanAsync(entity, "Edit", documentId.Value, ct)
            : await HasCapabilityAsync(entity, "Create", ct);
    }

    public async Task<bool> CanSubmitPreFactorAccountanciesAsync(Guid preFactorId, CancellationToken ct)
    {
        var rows = db.Accountancies.AsNoTracking().Where(row => row.pfid == preFactorId);
        var allowed = await ApplyAsync(rows, "ChangeStatus", ct);
        return await rows.AnyAsync(ct) && !await rows.AnyAsync(row => !allowed.Any(item => item.Id == row.Id), ct);
    }

    public async Task<bool> CanChatAsync(Guid id, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(UserId) || !await HasAsync("Chat", "View", ct)) return false;
        return await db.Chats.AsNoTracking().AnyAsync(m => m.Id == id &&
            db.MainChats.Any(c => c.Id == m.MainChatId && (c.FromUserId == UserId || c.ToUserId == UserId)), ct);
    }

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

    public Task<bool> CanChangePreFactorExpertAsync(Guid id, string action, CancellationToken ct) =>
        policies.PreFactors.CanChangeExpertAsync(id, action, ct);

    public async Task<bool> CanExportExcelAsync(string entity, CancellationToken ct)
    {
        if (!policies.SupportsExcelExport(entity)) return false;
        return await HasViewAsync(entity, ct) && await HasAnyAsync(entity, "ExportExcel", ct);
    }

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
            FinancialInvoice = canViewAccountancy && await policies.Accountancy.HasApprovalAsync(true, ct),
            SupplyInvoice = canViewAccountancy && await policies.Accountancy.HasApprovalAsync(false, ct),
            FinancialRequest = await Work("RequestAmount", "Pay"),
            FinancialDeal = await Work("Deal", "ApproveFinancial"),
            ManagingRequest = await Work("RequestAmount", "Approve"),
            ManagingTransfer = await Work("Transfer", "Approve")
        };
    }

    public Task<bool> HasDashboardSourceViewAsync(string entity, CancellationToken ct) => HasViewAsync(entity, ct);
    public Task<bool> IsExternalCustomerAsync(CancellationToken ct) => IsExternalCustomerCoreAsync(ct);
    private async Task<bool> IsExternalCustomerCoreAsync(CancellationToken ct) => await context.ExternalPersonAsync(ct) != null;
    public async Task<bool> CanOpenPreFactorExpertEditorAsync(CancellationToken ct) =>
        await HasViewAsync("PreFactor", ct) &&
        (await HasAnyAsync("PreFactor", "ChangeSalesExpert", ct) || await HasAnyAsync("PreFactor", "ChangeSupplyExpert", ct));
    public async Task<bool> CanReassignPreFactorExpertsAsync(Guid id, CancellationToken ct) =>
        await CanChangePreFactorExpertAsync(id, "ChangeSalesExpert", ct) || await CanChangePreFactorExpertAsync(id, "ChangeSupplyExpert", ct);
    public async Task<bool> CanOpenDepositFinancialAsync(CancellationToken ct)
    {
        if (!await HasViewAsync("Accountancy", ct)) return false;
        foreach (var action in CRM.Core.Domain.AccessCatalog.Policies.AccountancyAccessRules.DestinationActions)
            if (await HasAnyAsync("Accountancy", action, ct)) return true;
        return false;
    }
    public Task<bool> CanViewExternalInvoicesAsync(CancellationToken ct) => HasAsync("Factor", "ViewExternal", ct);
    public async Task<bool> CanExportDepositAsync(Guid id, CancellationToken ct) =>
        await CanOpenDepositFinancialAsync(ct) && await CanAsync("Accountancy", "ExportExternal", id, ct);
    private Task<CartableAccessState>? cartableAccess;
    public Task<CartableAccessState> GetCartableAccessAsync(CancellationToken ct) => cartableAccess ??= ResolveCartableAccessAsync(ct);

}
