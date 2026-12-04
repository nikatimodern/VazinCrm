#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AppUsers.Entities;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>Protect administration continuity using persisted grants, including explicit denies.</summary>
internal static class AccessAdministratorSafety
{
    private static readonly string[] Required = ["View", "ViewAccess", "ManageAccess"];

    public static async Task<bool> HasManagerAsync(UserContextDb db, CRMContextDb crm, CancellationToken ct, string? userId = null)
    {
        var permissionIds = await db.AccessPermissions.AsNoTracking()
            .Where(p => p.IsActive && p.AccessEntity.IsActive && p.AccessEntity.Key == "ASetting" && Required.Contains(p.Key))
            .Select(p => p.Id).ToArrayAsync(ct);
        if (permissionIds.Length != Required.Length) return false;
        IQueryable<AppUser> candidates = db.Users.AsNoTracking().Where(u => !u.OrganAdmin &&
            (!u.LockoutEnabled || !u.LockoutEnd.HasValue || u.LockoutEnd <= DateTimeOffset.UtcNow));
        if (userId != null) candidates = candidates.Where(u => u.Id == userId);
        foreach (var permissionId in permissionIds)
            candidates = candidates.Where(u =>
                db.AccessUserPermissions.Any(g => g.UserId == u.Id && g.AccessPermissionId == permissionId && g.IsAllowed && g.Scope == AccessScopes.All) ||
                !db.AccessUserPermissions.Any(g => g.UserId == u.Id && g.AccessPermissionId == permissionId) &&
                db.AccessRolePermissions.Any(g => g.AccessPermissionId == permissionId && g.Scope == AccessScopes.All &&
                    db.UserRoles.Any(m => m.UserId == u.Id && m.RoleId == g.RoleId)));
        var includesConditions = await db.AccessPermissions.AnyAsync(p => permissionIds.Contains(p.Id) && p.RuleSettings != null, ct) ||
            await db.AccessUserPermissions.AnyAsync(g =>
            permissionIds.Contains(g.AccessPermissionId) && g.ConditionSettings != null, ct) ||
            await db.AccessRolePermissions.AnyAsync(g => permissionIds.Contains(g.AccessPermissionId) && g.ConditionSettings != null, ct);
        if (!includesConditions) return await candidates.AnyAsync(ct);

        var ids = await candidates.Select(user => user.Id).ToArrayAsync(ct);
        var scopes = new AccessScopeService(db);
        foreach (var batch in ids.Chunk(250))
        {
            await scopes.PreloadAsync(batch, ct);
            foreach (var id in batch)
            {
                var access = new DocumentAccessService(new ManagerSubject(id), scopes, crm, new SalesDocumentAccess(scopes));
                if (await access.HasAsync("ASetting", "View", ct) && await access.HasAsync("ASetting", "ViewAccess", ct) &&
                    await access.HasAsync("ASetting", "ManageAccess", ct)) return true;
            }
        }
        return false;
    }

    private sealed record ManagerSubject(string UserId) : IAccessSubject
    {
        public bool IsAuthenticated => true;
    }
}
