using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Attachments.Enum;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public async Task<bool> OwnsAttachmentsAsync(Guid parentId, IEnumerable<Guid> attachmentIds, CancellationToken ct, _AttachType? type = null)
    {
        var files = db.Attachments.AsNoTracking().Where(file => file.EntityId == parentId);
        if (type.HasValue) files = files.Where(file => file._AttachType == type.Value);
        foreach (var ids in attachmentIds.Where(id => id != Guid.Empty).Distinct().Chunk(1000))
        {
            if (parentId == Guid.Empty || await files.CountAsync(file => ids.Contains(file.Id), ct) != ids.Length)
                return false;
        }
        return true;
    }

    public async Task<bool> CanReadAttachmentPathAsync(string path, CancellationToken ct)
    {
        if (!subject.IsAuthenticated) return false;
        var normalized = path.Replace('\\', '/');
        if (!normalized.StartsWith('/')) normalized = "/" + normalized;
        var relative = normalized[1..];
        var owners = await db.Attachments.AsNoTracking()
            .Where(file => !file.IsDeleted && file.EntityId.HasValue && file.Url != null &&
                (file.Url.Replace("\\", "/") == normalized || file.Url.Replace("\\", "/") == relative))
            .Select(file => new { Id = file.EntityId.Value, Type = file._AttachType }).Distinct().Take(2).ToListAsync(ct);
        if (owners.Count != 1) return false;
        var owner = owners[0];
        return owner.Type switch
        {
            _AttachType.Chat => await CanChatAsync(owner.Id, ct),
            _AttachType.ContractAttach => await CanAsync("Contract", "View", owner.Id, ct) &&
                await db.Contracts.AnyAsync(row => row.Id == owner.Id && !row.IsDeleted, ct),
            _AttachType.AcceptedCusPreFactor or _AttachType.UploadCustomerPf or _AttachType.UploadSalesExpertPf =>
                await CanAsync("PreFactor", "View", owner.Id, ct),
            _AttachType.DocPayFactor or _AttachType.DocPayPreFactor => await CanReadDepositAttachmentAsync(owner.Id, ct),
            _AttachType.SupplyFactor => await CanAsync("SupplyFactor", "View", owner.Id, ct),
            _AttachType.Payment => await CanAsync("Payment", "View", owner.Id, ct),
            _AttachType.Cash => await CanAsync("Cash", "View", owner.Id, ct),
            _AttachType.requestAmount => await CanAsync("RequestAmount", "View", owner.Id, ct),
            _AttachType.transfer => await CanAsync("Transfer", "View", owner.Id, ct),
            _ => false
        };
    }

    private async Task<bool> CanReadDepositAttachmentAsync(Guid id, CancellationToken ct)
    {
        if (!await CanAsync("Accountancy", "View", id, ct)) return false;
        var deposit = await db.Accountancies.AsNoTracking().Where(row => row.Id == id && !row.IsDeleted)
            .Select(row => new { row.pfid, row.fid }).SingleOrDefaultAsync(ct);
        return deposit != null &&
            (!deposit.pfid.HasValue || await CanAsync("PreFactor", "View", deposit.pfid.Value, ct)) &&
            (!deposit.fid.HasValue || await CanAsync("Factor", "View", deposit.fid.Value, ct));
    }
}
