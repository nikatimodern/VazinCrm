#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Framework.Domain;

namespace CRM.Core.Domain.AccessCatalog.Policies;

/// <summary>Creator ownership only. Entity-specific rules belong to their registered policies.</summary>
public static class DocumentOwnerAccessRules
{
    public static Expression<Func<T, bool>> For<T>(DealOwnerAccess owners) where T : BaseEntity
    {
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        return row => (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper())) &&
                      !excluded.Contains((row.UserCreatorID ?? "").ToUpper());
    }
}
