#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public async Task<bool> OwnsAttachmentsAsync(Guid parentId, IEnumerable<Guid> attachmentIds, CancellationToken ct, _AttachType? type = null)
    {
        var files = db.Attachments.AsNoTracking().Where(file => !file.IsDeleted && file.EntityId == parentId);
        if (type.HasValue) files = files.Where(file => file._AttachType == type.Value);
        foreach (var ids in attachmentIds.Where(id => id != Guid.Empty).Distinct().Chunk(1000))
        {
            if (parentId == Guid.Empty || await files.CountAsync(file => ids.Contains(file.Id), ct) != ids.Length)
                return false;
        }
        return true;
    }

    public Task<bool> CanCreateAttachmentAsync(Attachment proposal, bool parentCreated, CancellationToken ct) =>
        parentCreated ? policies.AllowsNewParentAttachmentAsync(proposal, ct) : CanCreateAsync(proposal, ct);

    private static readonly HashSet<string> AllowedUploadExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "jpg", "jpeg", "png", "gif", "webp", "jfif", "bmp", "tif", "tiff", "pdf", "doc", "docx",
        "xls", "xlsx", "ppt", "pptx", "txt", "csv", "sql", "zip", "rar", "7z"
    };

    public async Task<IList<Attachment>?> PrepareAttachmentChangesAsync(Guid parentId, _AttachType type,
        IEnumerable<Attachment>? submitted, string actorName, CancellationToken ct, bool parentCreated = false)
    {
        if (!subject.IsAuthenticated || string.IsNullOrWhiteSpace(UserId)) return null;
        var inputs = (submitted ?? []).ToArray();
        if (inputs.Any(file => file == null)) return null;
        var additions = inputs.Where(file => file.Id == Guid.Empty && !file.IsDeleted).ToArray();
        var deleteIds = inputs.Where(file => file.Id != Guid.Empty && file.IsDeleted).Select(file => file.Id).Distinct().ToArray();
        var result = new List<Attachment>();
        if (inputs.Length == 0) return result;
        if (parentId == Guid.Empty || AttachmentAccessRules.ParentEntity(type) == null) return null;

        // A non-new submitted ID must belong to this active parent and type even
        // when it is retained rather than deleted. Do not silently accept foreign IDs.
        var existingIds = inputs.Where(file => file.Id != Guid.Empty).Select(file => file.Id);
        if (!await OwnsAttachmentsAsync(parentId, existingIds, ct, type)) return null;
        if (additions.Length == 0 && deleteIds.Length == 0) return result;

        if (additions.Length > 0)
        {
            // All new files share the same server-established owner, parent and attachment type.
            var proposal = new Attachment { EntityId = parentId, _AttachType = type, UserCreatorID = UserId };
            if (!await CanCreateAttachmentAsync(proposal, parentCreated, ct)) return null;
            foreach (var input in additions)
            {
                var extension = input.fileExten?.TrimStart('.').ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(extension) || !AllowedUploadExtensions.Contains(extension) ||
                    input.File == null || input.File.LongLength == 0 || input.File.LongLength > 20L * 1024 * 1024)
                    return null;
                var filename = System.IO.Path.GetFileName((input.Filename ?? "file").Replace('\\', '/'));
                result.Add(new Attachment
                {
                    EntityId = parentId, _AttachType = type, _AttachTypeTxt = type.ToString(),
                    UserCreatorID = UserId, UserCreator = actorName,
                    Filename = string.IsNullOrWhiteSpace(filename) ? "file" : filename,
                    fileExten = extension, File = input.File, FileSize = input.File.LongLength
                });
            }
        }

        if (deleteIds.Length > 0)
        {
            var allowed = await AllowedIdsAsync("Attachment", "Delete", deleteIds, ct);
            if (deleteIds.Any(id => !allowed.Contains(id))) return null;
            foreach (var page in deleteIds.Chunk(1000))
            {
                var stored = await db.Attachments.AsNoTracking().Where(file => !file.IsDeleted &&
                    file.EntityId == parentId && file._AttachType == type && page.Contains(file.Id)).ToListAsync(ct);
                if (stored.Count != page.Length) return null;
                foreach (var file in stored)
                {
                    file.IsDeleted = true;
                    file.UserModifyID = UserId;
                    file.UserModify = actorName;
                    file.ModifyDate = DateTime.Now;
                    result.Add(file);
                }
            }
        }
        return await IsWriteAuthorityCurrentAsync(ct) ? result : null;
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
