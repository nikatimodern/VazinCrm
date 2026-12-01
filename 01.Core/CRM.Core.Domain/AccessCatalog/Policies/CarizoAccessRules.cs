#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Carizos.Entities;

namespace CRM.Core.Domain.AccessCatalog.Policies;

/// <summary>Owner/assignee rules shared by SQL filtering and already-visible card capabilities.</summary>
public static class CarizoAccessRules
{
    public static Expression<Func<Carizo, bool>> For(string action, DealOwnerAccess owners, DealOwnerAccess assignments)
    {
        if (action == "Assign") return DocumentOwnerAccessRules.For<Carizo>(owners);
        var all = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        var managesCreated = action is "View" or "Edit" or "Delete";
        var assignAll = assignments.AllowedOwnerIds == null;
        var assignAllowed = (assignments.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var assignExcluded = assignments.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        return row => (all || allowed.Contains((row.AssignUserId ?? "").ToUpper()) ||
            (managesCreated && allowed.Contains((row.UserCreatorID ?? "").ToUpper()) &&
             (assignAll || assignAllowed.Contains((row.UserCreatorID ?? "").ToUpper())) &&
             !assignExcluded.Contains((row.UserCreatorID ?? "").ToUpper()))) &&
            !excluded.Contains((row.AssignUserId ?? "").ToUpper()) &&
            (!managesCreated || !excluded.Contains((row.UserCreatorID ?? "").ToUpper()));
    }
}
