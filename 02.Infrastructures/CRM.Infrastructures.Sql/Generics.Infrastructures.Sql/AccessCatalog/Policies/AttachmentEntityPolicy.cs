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
        AttachmentAccessRules.ParentEntities
            .Select(entity => new PermissionKey(entity, "View")).ToArray();

    public override bool RequiresView(string action) => !AttachmentAccessRules.TryParsePermission(action, out _, out _) &&
        base.RequiresView(action);

    public override async Task<IQueryable<Attachment>> ApplyAsync(IQueryable<Attachment> query, string action, CancellationToken ct)
    {
        if (AttachmentAccessRules.IsOperation(action))
        {
            var active = query.Where(row => !row.IsDeleted && row.EntityId.HasValue && row.EntityId != Guid.Empty);
            var ids = active.Where(row => false).Select(row => row.Id);
            foreach (var type in AttachmentAccessRules.KnownTypes.Where(AttachmentAccessRules.HasIndependentPermission))
            {
                var permission = AttachmentAccessRules.Permission(action, type);
                if (await Registry.HasAnyAsync(Entity, permission, ct))
                    ids = ids.Union((await ApplyAsync(active, permission, ct)).Select(row => row.Id));
            }

            // Types sharing an immediate parent and operation share the same scoped SQL query.
            foreach (var group in AttachmentAccessRules.KnownTypes
                         .Where(type => !AttachmentAccessRules.HasIndependentPermission(type))
                         .GroupBy(type => (Parent: AttachmentAccessRules.ParentEntity(type)!,
                             Action: AttachmentAccessRules.ParentOperation(type, action))))
            {
                var types = group.ToArray();
                var parents = await ParentIdsAsync(group.Key.Parent, ct, group.Key.Action);
                ids = ids.Union(active.Where(row => types.Contains(row._AttachType) &&
                    parents.Contains(row.EntityId)).Select(row => row.Id));
            }
            // A submitter can remove their own pending receipt from a visible
            // pre-factor. Removing another submitter's receipt requires scoped Edit.
            if (action == "Delete" && !string.IsNullOrEmpty(Context.UserId))
            {
                var userId = Context.UserId;
                var visible = await ParentIdsAsync("PreFactor", ct);
                ids = ids.Union(active.Where(row => (row._AttachType == _AttachType.UploadCustomerPf ||
                    row._AttachType == _AttachType.UploadSalesExpertPf) && row.UserCreatorID == userId &&
                    visible.Contains(row.EntityId)).Select(row => row.Id));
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
        if (!AttachmentAccessRules.TryParsePermission(action, out var operation, out var type) ||
            AttachmentAccessRules.ParentEntity(type) is not string entity)
            return query.Where(row => false);
        var parentIds = await ParentIdsAsync(entity, ct);
        var visible = query.Where(row => !row.IsDeleted && row._AttachType == type &&
            row.EntityId.HasValue && row.EntityId != Guid.Empty && parentIds.Contains(row.EntityId));

        // Binary Chat grants never bypass conversation membership or message authorship.
        if (type == _AttachType.Chat)
        {
            var chatGrant = await OwnersAsync(action, ct);
            if (chatGrant.AllowedOwnerIds != null || chatGrant.ExcludedOwnerIds.Length != 0)
                return visible.Where(row => false);
            if (operation == "View") return visible;

            var userId = Context.UserId;
            var ownMessages = Context.Database.Chats.AsNoTracking()
                .Where(message => !message.IsDeleted && message.UserCreatorID == userId)
                .Select(message => (Guid?)message.Id);
            return visible.Where(row => ownMessages.Contains(row.EntityId));
        }

        if (type != _AttachType.AcceptedCusPreFactor || operation == "View")
            return await base.ApplyActionAsync(visible, action, ct);

        // Manual approval creation is scoped to the pre-factor creator.
        // Deletion accepts either the pre-factor creator or the file creator.
        var owners = await OwnersAsync(action, ct);
        var ownedParents = Context.Database.PreFactors.AsNoTracking().Where(row => !row.IsDeleted)
            .Where(DocumentOwnerAccessRules.For<CRM.Core.Domain.PreFactors.Entities.PreFactor>(owners))
            .Select(row => (Guid?)row.Id);
        if (operation == "Create")
            return visible.Where(row => ownedParents.Contains(row.EntityId));

        // Explicit owner exclusions must not be bypassed via the alternate owner.
        if (owners.ExcludedOwnerIds.Length > 0)
        {
            var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
            var excludedParents = Context.Database.PreFactors.AsNoTracking()
                .Where(row => !row.IsDeleted && excluded.Contains((row.UserCreatorID ?? "").ToUpper()))
                .Select(row => (Guid?)row.Id);
            visible = visible.Where(row => !excluded.Contains((row.UserCreatorID ?? "").ToUpper()) &&
                !excludedParents.Contains(row.EntityId));
        }
        var ownedFiles = (await base.ApplyActionAsync(visible, action, ct)).Select(row => row.Id);
        return visible.Where(row => ownedParents.Contains(row.EntityId) || ownedFiles.Contains(row.Id));
    }

    internal override async Task<bool> AllowsProposedScopeAsync(Attachment row, string action, CancellationToken ct)
    {
        if (row.IsDeleted || row.EntityId is not Guid parentId || parentId == Guid.Empty ||
            !AttachmentAccessRules.TryParsePermission(action, out var operation, out var type) || row._AttachType != type ||
            AttachmentAccessRules.ParentEntity(type) is not string entity)
            return false;

        var owners = await OwnersAsync(action, ct);
        if (type == _AttachType.Chat)
        {
            if (owners.AllowedOwnerIds != null || owners.ExcludedOwnerIds.Length != 0 ||
                !string.Equals(row.UserCreatorID, Context.UserId, StringComparison.OrdinalIgnoreCase))
                return false;
            var userId = Context.UserId;
            if (operation != "View" && !await Context.Database.Chats.AsNoTracking().AnyAsync(
                    message => !message.IsDeleted && message.Id == parentId &&
                        message.UserCreatorID == userId, ct))
                return false;
        }
        else if (type == _AttachType.AcceptedCusPreFactor && operation == "Create")
        {
            if (!string.Equals(row.UserCreatorID, Context.UserId, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!await Context.Database.PreFactors.AsNoTracking().Where(parent => !parent.IsDeleted)
                    .Where(DocumentOwnerAccessRules.For<CRM.Core.Domain.PreFactors.Entities.PreFactor>(owners))
                    .AnyAsync(parent => parent.Id == parentId, ct))
                return false;
        }
        else if (!DocumentOwnerAccessRules.For<Attachment>(owners).Compile()(row))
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
            // A payment document belongs to the accountancy record, not to the
            // pre-factor/factor referenced by that accountancy. Its exact payment
            // method View and mutation rules are evaluated by Accountancy's policy.
            case "Accountancy": return await VisibleIdsAsync(db.Accountancies, ct, action);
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
