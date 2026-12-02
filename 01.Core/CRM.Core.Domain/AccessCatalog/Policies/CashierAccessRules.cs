#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Cashes.Entities;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class CashierAccessRules
{
    public static Expression<Func<Cashier, bool>> For(DealOwnerAccess owners, string action)
    {
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        var allowedIds = ToGuids(allowed);
        var excludedIds = ToGuids(excluded);
        Expression<Func<Cashier, bool>> filter = row =>
            (unrestricted || allowedIds.Contains(row.UserId)) && !excludedIds.Contains(row.UserId);
        return filter;
    }

    private static Guid[] ToGuids(string[] ids) =>
        ids.Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse).ToArray();
}
