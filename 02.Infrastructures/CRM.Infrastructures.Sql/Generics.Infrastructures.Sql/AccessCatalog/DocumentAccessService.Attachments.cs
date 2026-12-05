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
        var ids = await db.Attachments.AsNoTracking()
            .Where(file => !file.IsDeleted && file.EntityId.HasValue && file.Url != null &&
                (file.Url.Replace('\\', '/') == normalized || file.Url.Replace('\\', '/') == relative))
            .Select(file => file.Id).Distinct().Take(2).ToListAsync(ct);
        return ids.Count == 1 && await CanAsync("Attachment", "View", ids[0], ct);
    }

}
