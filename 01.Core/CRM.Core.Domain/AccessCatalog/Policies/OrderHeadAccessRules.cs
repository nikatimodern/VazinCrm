#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Orders.Entities;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class OrderHeadAccessRules
{
    public static Expression<Func<OrderHead, bool>> For(DealOwnerAccess owners, string action)
    {
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        var allowedIds = ToGuids(allowed);
        var excludedIds = ToGuids(excluded);
        Expression<Func<OrderHead, bool>> filter = row =>
            (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper()) ||
             (row.UserTaminId.HasValue && allowedIds.Contains(row.UserTaminId.Value))) &&
            !excluded.Contains((row.UserCreatorID ?? "").ToUpper()) &&
            (!row.UserTaminId.HasValue || !excludedIds.Contains(row.UserTaminId.Value));
        return filter;
    }

    private static Guid[] ToGuids(string[] ids) =>
        ids.Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse).ToArray();
}
