#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AppUsers.Entities;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>Protect administration continuity using persisted grants, including explicit denies.</summary>
internal static class AccessAdministratorSafety
{
    private static readonly string[] Required = ["View", "ViewAccess", "ManageAccess"];

    public static async Task<bool> HasManagerAsync(UserContextDb db, CancellationToken ct, string? userId = null)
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
        return await candidates.AnyAsync(ct);
    }
}
