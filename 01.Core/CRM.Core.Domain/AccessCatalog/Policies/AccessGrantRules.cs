#nullable enable
using System.Collections.Generic;
using System.Linq;
using CRM.Core.Domain.AccessCatalog.Entities;

namespace CRM.Core.Domain.AccessCatalog.Policies;

/// <summary>Role union followed by a replacing individual override; shared with administration previews.</summary>
public static class AccessGrantRules
{
    public static bool IsValidRoleScope(bool supportsScope, byte scope) =>
        AccessScopes.IsGrant(scope) && (scope != AccessScopes.Own || supportsScope);

    public static byte Resolve(string entity, bool supportsScope, IEnumerable<byte> roleScopes, bool? isAllowed, byte overrideScope = 0)
    {
        if (isAllowed.HasValue)
            return isAllowed.Value && AccessScopes.IsOverrideGrant(overrideScope) &&
                (overrideScope == AccessScopes.All || supportsScope) &&
                (overrideScope is not (AccessScopes.SelectedUsers or AccessScopes.AllExceptSelectedUsers) || AccessScopes.SupportsSelectedOwners(entity))
                ? overrideScope : AccessScopes.None;
        return roleScopes.Where(scope => IsValidRoleScope(supportsScope, scope)).DefaultIfEmpty(AccessScopes.None).Max();
    }
}
