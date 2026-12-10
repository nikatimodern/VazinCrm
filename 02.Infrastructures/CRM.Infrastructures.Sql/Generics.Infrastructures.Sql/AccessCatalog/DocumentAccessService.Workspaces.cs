#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Deals.Enums;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public async Task<DealDocumentCreationAccess?> GetRelatedDocumentCreationAsync(Guid id, CancellationToken ct)
    {
        var deals = await DealsAsync(db.Deals.AsNoTracking().Where(deal => deal.Id == id), "View", ct);
        var parent = await deals.Select(deal => new { deal.CustomerId, deal.FinancialStatus }).SingleOrDefaultAsync(ct);
        if (parent == null) return null;
        if (parent.CustomerId is Guid customerId && !await CanCustomerAsync(customerId, "View", ct))
            return new(false, false);
        return new(
            parent.FinancialStatus != DealFinancialStausEnum.تایید_شده &&
                await HasViewAsync("PreFactor", ct) && await HasAsync("PreFactor", "Create", ct),
            await HasViewAsync("Report", ct) && await HasAsync("Report", "Create", ct));
    }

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

    public async Task<bool> CanNotifyAssignedSupplyExpertAsync(Guid preFactorId, string recipientId, CancellationToken ct)
    {
        if (preFactorId == Guid.Empty || !Guid.TryParse(recipientId, out var assignedId)) return false;
        var row = await db.PreFactors.AsNoTracking().SingleOrDefaultAsync(p => p.Id == preFactorId, ct);
        if (row == null || row.UserTaminId != assignedId ||
            !CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(row, "ResendTamin")) return false;
        RecordAccessTarget[] sources = row.CustomerId is Guid customerId
            ? [new("PreFactor", row.Id), new("Customer", customerId)]
            : [new("PreFactor", row.Id)];
        return (await AllowedRecipientsAsync([recipientId], sources, ct)).Contains(recipientId);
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
            if (!await HasAsync(entity, "View", ct))
                return false;
        }
        return true;
    }

    public async Task<IQueryable<T>> ApplyDashboardOwnersAsync<T>(IQueryable<T> query, string action, string ownerProperty, CancellationToken ct)
        where T : class
    {

        if (!CRM.Core.Domain.AccessCatalog.Modules.Dashboard.SupportsScope(action)) return query.Where(x => false);
        IQueryable<T>? result = null;
        foreach (var owners in await policies.DestinationOwnersAsync("Dashboard", action, ct))
        {
            if (owners.AllowedOwnerIds is { Length: 0 }) continue;
            if (owners.AllowedOwnerIds == null && owners.ExcludedOwnerIds.Length == 0) return query;
            var branch = query;
            if (owners.AllowedOwnerIds is { } allowed)
                branch = branch.Where(x => allowed.Contains(EF.Property<string>(x, ownerProperty)));
            if (owners.ExcludedOwnerIds.Length > 0)
            {
                var excluded = owners.ExcludedOwnerIds;
                branch = branch.Where(x => !excluded.Contains(EF.Property<string>(x, ownerProperty)));
            }
            result = result == null ? branch : result.Union(branch);
        }
        return result ?? query.Where(row => false);
    }

    public async Task<IQueryable<Accountancy>> ReceivedChecksAsync(IQueryable<Accountancy> query, CancellationToken ct)
    {
        // Incoming cheques are Accountancy rows, not issued Check entities.
        // Project only Check.View grant branches whose conditions/dependencies can
        // be evaluated on the shared owner scope; never widen record-only grants.
        if (!await HasViewAsync("Check", ct)) return query.Where(row => false);
        IQueryable<Guid>? visible = null;
        foreach (var owners in await policies.DestinationOwnersAsync("Check", "View", ct))
        {
            if (owners.AllowedOwnerIds is { Length: 0 }) continue;
            var ids = query.Where(DocumentOwnerAccessRules.For<Accountancy>(owners)).Select(row => row.Id);
            visible = visible == null ? ids : visible.Union(ids);
        }
        return visible == null ? query.Where(row => false) : query.Where(row => visible.Contains(row.Id));
    }

    public Task<bool> CanChangePreFactorExpertAsync(Guid id, string action, CancellationToken ct) =>
        action is "ChangeSalesExpert" or "ChangeSupplyExpert"
            ? CanAsync("PreFactor", action, id, ct)
            : Task.FromResult(false);

    public async Task<bool> CanExportExcelAsync(string entity, CancellationToken ct)
    {
        if (!policies.SupportsExcelExport(entity)) return false;
        return await HasViewAsync(entity, ct) && await HasAnyAsync(entity, "ExportExcel", ct);
    }

    private async Task<CartableAccessState> ResolveCartableAccessAsync(CancellationToken ct)
    {
        if (!subject.IsAuthenticated)
            return new CartableAccessState();

        Task<bool> Work(string entity, string action) => HasCapabilityAsync(entity, action, ct);
        var canViewAccountancy = await HasViewAsync("Accountancy", ct);
        return new CartableAccessState
        {
            PreFactor = await HasViewAsync("PreFactor", ct),
            Factor = await HasViewAsync("Factor", ct),
            CanApprovePreFactorFinancial = await Work("PreFactor", "ApproveFinancial"),
            CanApprovePreFactorSupply = await Work("PreFactor", "ApproveTamin"),
            CanApprovePreFactorSales = await Work("PreFactor", "ApproveSales"),
            CanViewAccountancy = canViewAccountancy,
            CanApproveAccountancy = canViewAccountancy && await policies.Accountancy.HasApprovalAsync(null, ct),
            CanPayRequestAmount = await Work("RequestAmount", "Pay"),
            CanApproveDealFinancial = await Work("Deal", "ApproveFinancial"),
            CanApproveRequestAmount = await Work("RequestAmount", "Approve"),
            CanApproveTransfer = await Work("Transfer", "Approve")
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
