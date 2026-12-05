#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Framework.Domain;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

/// <summary>Attachment grants and owner scope intersect the exact, type-specific parent visibility.</summary>
internal sealed class AttachmentEntityPolicy(AccessPolicyContext context) : RelatedEntityPolicy<Attachment>(context)
{
    public override IReadOnlyList<PermissionKey> RelatedViews { get; } =
        AttachmentAccessRules.ParentEntities.Append("Factor").Distinct(StringComparer.Ordinal)
            .Select(entity => new PermissionKey(entity, "View")).ToArray();

    protected override async Task<IQueryable<Attachment>> ApplyActionAsync(IQueryable<Attachment> query, string action, CancellationToken ct)
    {
        var preFactors = await ParentIdsAsync("PreFactor", ct);
        var accountancies = await ParentIdsAsync("Accountancy", ct);
        var contracts = await ParentIdsAsync("Contract", ct);
        var chats = await ParentIdsAsync("Chat", ct);
        var supplyFactors = await ParentIdsAsync("SupplyFactor", ct);
        var payments = await ParentIdsAsync("Payment", ct);
        var cashes = await ParentIdsAsync("Cash", ct);
        var requests = await ParentIdsAsync("RequestAmount", ct);
        var transfers = await ParentIdsAsync("Transfer", ct);
        var preFactorTypes = AttachmentAccessRules.TypesForParent("PreFactor");
        var accountancyTypes = AttachmentAccessRules.TypesForParent("Accountancy");

        query = query.Where(row => !row.IsDeleted && row.EntityId.HasValue && row.EntityId != Guid.Empty &&
            ((preFactorTypes.Contains(row._AttachType) && preFactors.Contains(row.EntityId)) ||
             (accountancyTypes.Contains(row._AttachType) && accountancies.Contains(row.EntityId)) ||
             (row._AttachType == _AttachType.ContractAttach && contracts.Contains(row.EntityId)) ||
             (row._AttachType == _AttachType.Chat && chats.Contains(row.EntityId)) ||
             (row._AttachType == _AttachType.SupplyFactor && supplyFactors.Contains(row.EntityId)) ||
             (row._AttachType == _AttachType.Payment && payments.Contains(row.EntityId)) ||
             (row._AttachType == _AttachType.Cash && cashes.Contains(row.EntityId)) ||
             (row._AttachType == _AttachType.requestAmount && requests.Contains(row.EntityId)) ||
             (row._AttachType == _AttachType.transfer && transfers.Contains(row.EntityId))));
        return await base.ApplyActionAsync(query, action, ct);
    }

    internal override async Task<bool> AllowsProposedScopeAsync(Attachment row, string action, CancellationToken ct)
    {
        if (row.IsDeleted || row.EntityId is not Guid parentId || parentId == Guid.Empty ||
            AttachmentAccessRules.ParentEntity(row._AttachType) is not string entity ||
            !DocumentOwnerAccessRules.For<Attachment>(await OwnersAsync(action, ct)).Compile()(row))
            return false;

        return await (await ParentIdsAsync(entity, ct)).AnyAsync(id => id == parentId, ct);
    }

    private async Task<IQueryable<Guid?>> VisibleIdsAsync<T>(IQueryable<T> rows, CancellationToken ct) where T : BaseEntity =>
        (await Registry.ApplyRelatedAsync(rows.AsNoTracking().Where(row => !row.IsDeleted), "View", ct))
            .Select(row => (Guid?)row.Id);

    private async Task<IQueryable<Guid?>> ParentIdsAsync(string entity, CancellationToken ct)
    {
        var db = Context.Database;
        switch (entity)
        {
            case "PreFactor": return await VisibleIdsAsync(db.PreFactors, ct);
            case "Contract": return await VisibleIdsAsync(db.Contracts, ct);
            case "SupplyFactor": return await VisibleIdsAsync(db.SupplyFactors, ct);
            case "Payment": return await VisibleIdsAsync(db.Payments, ct);
            case "Cash": return await VisibleIdsAsync(db.Cashes, ct);
            case "RequestAmount": return await VisibleIdsAsync(db.RequestAmounts, ct);
            case "Transfer": return await VisibleIdsAsync(db.Transfers, ct);
            case "Accountancy":
                var preFactors = await VisibleIdsAsync(db.PreFactors, ct);
                var factors = await VisibleIdsAsync(db.Factors, ct);
                var accounts = await Registry.ApplyRelatedAsync(db.Accountancies.AsNoTracking().Where(row => !row.IsDeleted), "View", ct);
                return accounts.Where(row => (!row.pfid.HasValue || preFactors.Contains(row.pfid)) &&
                    (!row.fid.HasValue || factors.Contains(row.fid))).Select(row => (Guid?)row.Id);
            case "Chat":
                var userId = Context.UserId;
                if (string.IsNullOrEmpty(userId) || !await Registry.HasAsync("Chat", "View", ct))
                    return db.Chats.Where(row => false).Select(row => (Guid?)row.Id);
                return db.Chats.AsNoTracking().Where(row => !row.IsDeleted && db.MainChats.Any(parent => !parent.IsDeleted && parent.Id == row.MainChatId &&
                    (parent.FromUserId == userId || parent.ToUserId == userId))).Select(row => (Guid?)row.Id);
            default:
                return db.Attachments.Where(row => false).Select(row => (Guid?)row.Id);
        }
    }
}
