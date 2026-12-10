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

/// <summary>Independent grants intersect parent visibility. Other attachment operations inherit the exact parent record permissions.</summary>
internal sealed class AttachmentEntityPolicy(AccessPolicyContext context) : RelatedEntityPolicy<Attachment>(context)
{
    public override IReadOnlyList<PermissionKey> RelatedViews { get; } =
        AttachmentAccessRules.ParentEntities.Append("Factor").Distinct(StringComparer.Ordinal)
            .Select(entity => new PermissionKey(entity, "View")).ToArray();

    public override bool RequiresView(string action) => !AttachmentAccessRules.TryParsePermission(action, out _, out _) &&
        base.RequiresView(action);

    public override async Task<IQueryable<Attachment>> ApplyAsync(IQueryable<Attachment> query, string action, CancellationToken ct)
    {
        if (AttachmentAccessRules.IsOperation(action))
        {
            var active = query.Where(row => !row.IsDeleted && row.EntityId.HasValue && row.EntityId != Guid.Empty);
            var ids = active.Where(row => false).Select(row => row.Id);
            foreach (var type in AttachmentAccessRules.KnownTypes)
            {
                if (AttachmentAccessRules.HasIndependentPermission(type))
                {
                    var permission = AttachmentAccessRules.Permission(action, type);
                    if (await Registry.HasAnyAsync(Entity, permission, ct))
                        ids = ids.Union((await ApplyAsync(active, permission, ct)).Select(row => row.Id));
                }
                else if (AttachmentAccessRules.ParentEntity(type) is string parent)
                {
                    var parentAction = AttachmentAccessRules.ParentOperation(type, action);
                    var parents = await ParentIdsAsync(parent, ct, parentAction);
                    ids = ids.Union(active.Where(row => row._AttachType == type && parents.Contains(row.EntityId)).Select(row => row.Id));
                }
            }
            return query.Where(row => ids.Contains(row.Id));
        }

        if (!AttachmentAccessRules.TryParsePermission(action, out var operation, out var attachmentType))
            return query.Where(row => false);

        var typed = query.Where(row => row._AttachType == attachmentType);
        if (operation != "View")
            typed = await base.ApplyAsync(typed, AttachmentAccessRules.Permission("View", attachmentType), ct);
        return await base.ApplyAsync(typed, action, ct);
    }

    protected override async Task<IQueryable<Attachment>> ApplyActionAsync(IQueryable<Attachment> query, string action, CancellationToken ct)
    {
        if (!AttachmentAccessRules.TryParsePermission(action, out _, out var type) ||
            AttachmentAccessRules.ParentEntity(type) is not string entity)
            return query.Where(row => false);
        var parentIds = await ParentIdsAsync(entity, ct);
        return await base.ApplyActionAsync(query.Where(row => !row.IsDeleted && row._AttachType == type &&
            row.EntityId.HasValue && row.EntityId != Guid.Empty && parentIds.Contains(row.EntityId)), action, ct);
    }

    internal override async Task<bool> AllowsProposedScopeAsync(Attachment row, string action, CancellationToken ct)
    {
        if (row.IsDeleted || row.EntityId is not Guid parentId || parentId == Guid.Empty ||
            !AttachmentAccessRules.TryParsePermission(action, out _, out var type) || row._AttachType != type ||
            AttachmentAccessRules.ParentEntity(type) is not string entity ||
            !DocumentOwnerAccessRules.For<Attachment>(await OwnersAsync(action, ct)).Compile()(row))
            return false;

        return await (await ParentIdsAsync(entity, ct)).AnyAsync(id => id == parentId, ct);
    }

    internal async Task<bool> AllowsInheritedProposalAsync(Attachment row, string action, bool parentCreated, CancellationToken ct)
    {
        if (row.Id != Guid.Empty || row.IsDeleted || row.EntityId is not Guid parentId || parentId == Guid.Empty ||
            AttachmentAccessRules.HasIndependentPermission(row._AttachType) ||
            AttachmentAccessRules.ParentEntity(row._AttachType) is not string entity || !AttachmentAccessRules.IsOperation(action))
            return false;

        var parentAction = AttachmentAccessRules.ParentOperation(row._AttachType, action, parentCreated);
        return await (await ParentIdsAsync(entity, ct, parentAction)).AnyAsync(id => id == parentId, ct);
    }

    private async Task<IQueryable<Guid?>> VisibleIdsAsync<T>(IQueryable<T> rows, CancellationToken ct, string action = "View") where T : BaseEntity =>
        (await Registry.ApplyRelatedAsync(rows.AsNoTracking().Where(row => !row.IsDeleted), action, ct))
            .Select(row => (Guid?)row.Id);

    private async Task<IQueryable<Guid?>> ParentIdsAsync(string entity, CancellationToken ct, string action = "View")
    {
        var db = Context.Database;
        switch (entity)
        {
            case "PreFactor": return await VisibleIdsAsync(db.PreFactors, ct, action);
            case "Contract": return await VisibleIdsAsync(db.Contracts, ct, action);
            case "SupplyFactor": return await VisibleIdsAsync(db.SupplyFactors, ct, action);
            case "Payment": return await VisibleIdsAsync(db.Payments, ct, action);
            case "Cash": return await VisibleIdsAsync(db.Cashes, ct, action);
            case "RequestAmount": return await VisibleIdsAsync(db.RequestAmounts, ct, action);
            case "Transfer": return await VisibleIdsAsync(db.Transfers, ct, action);
            case "Accountancy":
                var preFactors = await VisibleIdsAsync(db.PreFactors, ct);
                var factors = await VisibleIdsAsync(db.Factors, ct);
                var accounts = await Registry.ApplyRelatedAsync(db.Accountancies.AsNoTracking().Where(row => !row.IsDeleted), action, ct);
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
