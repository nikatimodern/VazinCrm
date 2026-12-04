using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CRM.Core.Domain.AccessCatalog.Repositories;

public static class DocumentAccessExtensions
{
    public static async Task<bool> CanCommitAsync(this IDocumentAccess access, string entity, string action, Guid id, CancellationToken ct) =>
        await access.CanAsync(entity, action, id, ct) && await access.IsWriteAuthorityCurrentAsync(ct);

    // Empty optional relationships have no records to authorize. Required selections are validated by the caller.
    public static async Task<bool> AllowsEveryAsync(this IDocumentAccess access, string entity, string action,
        IEnumerable<Guid> ids, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var requested = ids.ToHashSet();
        if (requested.Contains(Guid.Empty)) return false;
        return requested.Count == 0 || requested.SetEquals(await access.AllowedIdsAsync(entity, action, requested, ct));
    }
}
