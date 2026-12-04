using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using CRM.Core.Domain.AccessCatalog.Repositories;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class AccessStateRevision
{
    private static string Hash(object state) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(state)));
    public static string Role(IEnumerable<AccessRoleGrant> grants) => Hash(grants.OrderBy(g => g.AccessPermissionId)
        .Select(g => new { g.AccessPermissionId, g.Scope, g.ConditionRevision }).ToArray());
    public static string User(AccessUserState state) => Hash(new {
        roles = state.RoleIds.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
        overrides = state.Overrides.OrderBy(g => g.AccessPermissionId).Select(g => new {
            g.AccessPermissionId, g.IsAllowed, g.Scope, g.ConditionRevision,
            members = (g.SelectedUserIds ?? []).OrderBy(id => id, StringComparer.Ordinal).ToArray()
        }).ToArray()
    });
}
