#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Infrastructures.Sql.AccessCatalog.Policies;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class AccessCatalogRepository
{
    private static string GrantRevision(AccessPermission permission, string type, string target, bool? allowed, byte scope,
        IEnumerable<string> selected, string? conditions) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            permission.Id, permission.IsActive, EntityActive = permission.AccessEntity.IsActive, permission.SupportsScope, permission.GrantToAllAccounts,
            type, target, allowed, scope, conditions, selected = selected.OrderBy(id => id, StringComparer.Ordinal).ToArray()
        })));

    private static PermissionAssignmentConditions? ReadConditions(byte scope, string? stored)
    {
        if (stored == null) return null;
        var assignment = PermissionAssignmentStorage.Read(scope, stored);
        return new(assignment.Mode, assignment.Groups);
    }

    public async Task<PermissionAssignments?> PermissionAssignmentsAsync(Guid permissionId, string? search, string filter, int page, CancellationToken ct)
    {
        var permission = await db.AccessPermissions.AsNoTracking().Include(p => p.AccessEntity).SingleOrDefaultAsync(p => p.Id == permissionId, ct);
        if (permission == null) return null;
        var view = await db.AccessPermissions.AsNoTracking().SingleOrDefaultAsync(p => p.AccessEntityId == permission.AccessEntityId && p.Key == "View", ct);
        var ids = new[] { permission.Id, view?.Id ?? permission.Id }.Distinct().ToArray();
        var roles = await db.Roles.AsNoTracking().Select(r => new { r.Id, r.Name }).ToListAsync(ct);
        var grants = await db.AccessRolePermissions.AsNoTracking().Where(g => ids.Contains(g.AccessPermissionId)).ToListAsync(ct);
        var grantedRoleIds = grants.Select(g => g.RoleId).Distinct().ToArray();
        var memberships = await db.UserRoles.AsNoTracking().Where(m => grantedRoleIds.Contains(m.RoleId)).ToListAsync(ct);
        var memberCounts = await db.UserRoles.AsNoTracking().GroupBy(m => m.RoleId).Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Id, g => g.Count, ct);
        var users = await db.Users.AsNoTracking().Select(u => new { u.Id, u.FirstName, u.LastName, u.UserName, u.OrganAdmin }).ToListAsync(ct);
        var overrides = await db.AccessUserPermissions.AsNoTracking().Where(g => ids.Contains(g.AccessPermissionId)).ToListAsync(ct);
        var selected = await (from member in db.AccessUserScopeMembers.AsNoTracking()
            join target in db.Users.AsNoTracking() on member.TargetUserId equals target.Id into targets
            from target in targets.DefaultIfEmpty()
            where member.AccessPermissionId == permissionId
            select new { member.UserId, Target = new AccessScopeUser(member.TargetUserId,
                target == null ? "کاربر ناموجود" : ((target.FirstName ?? "") + " " + (target.LastName ?? "")).Trim(), target == null ? "" : target.UserName ?? "") }).ToListAsync(ct);
        var customByUser = overrides.ToLookup(g => g.UserId);
        var rolesByUser = memberships.ToLookup(m => m.UserId, m => m.RoleId);
        var grantsByRole = grants.ToLookup(g => g.RoleId);
        var selectedByUser = selected.ToLookup(m => m.UserId, m => m.Target);
        var roleNames = roles.ToDictionary(r => r.Id, r => r.Name ?? "");
        var active = permission.IsActive && permission.AccessEntity.IsActive;
        byte Resolve(string userId, AccessPermission? p)
        {
            if (p == null || !p.IsActive || !permission.AccessEntity.IsActive) return AccessScopes.None;
            var custom = customByUser[userId].SingleOrDefault(g => g.AccessPermissionId == p.Id);
            var scopes = rolesByUser[userId].SelectMany(id => grantsByRole[id]).Where(g => g.AccessPermissionId == p.Id).Select(g => g.Scope);
            if (p.GrantToAllAccounts) scopes = scopes.Append(AccessScopes.All);
            return AccessGrantRules.Resolve(permission.AccessEntity.Key, p.SupportsScope, scopes, custom?.IsAllowed, custom?.Scope ?? 0);
        }
        var roleRows = roles.OrderBy(r => r.Name).Select(role => {
            var grant = grantsByRole[role.Id].SingleOrDefault(g => g.AccessPermissionId == permissionId);
            var scope = AccessGrantRules.Resolve(permission.AccessEntity.Key, permission.SupportsScope, grant == null ? [] : new[] { grant.Scope }, null);
            return new PermissionRoleAssignment(role.Id, role.Name ?? "", scope, memberCounts.GetValueOrDefault(role.Id),
                GrantRevision(permission, "role", role.Id, grant == null ? null : true, grant?.Scope ?? 0, [], grant?.ConditionSettings),
                ReadConditions(grant?.Scope ?? 0, grant?.ConditionSettings));
        }).ToArray();
        var rows = users.Select(user => {
            var custom = customByUser[user.Id].SingleOrDefault(g => g.AccessPermissionId == permissionId);
            var selections = selectedByUser[user.Id].ToArray();
            var sources = rolesByUser[user.Id].Where(roleId => grantsByRole[roleId].Any(g => g.AccessPermissionId == permissionId &&
                AccessGrantRules.Resolve(permission.AccessEntity.Key, permission.SupportsScope, [g.Scope], null) > 0)).Select(id => roleNames.GetValueOrDefault(id, "")).OrderBy(name => name).ToArray();
            return new PermissionUserAssignment(user.Id, ((user.FirstName ?? "") + " " + (user.LastName ?? "")).Trim(), user.UserName ?? "",
                Resolve(user.Id, permission), Resolve(user.Id, view), custom?.IsAllowed, custom?.Scope ?? 0, sources, selections, !user.OrganAdmin,
                GrantRevision(permission, "user", user.Id, custom?.IsAllowed, custom?.Scope ?? 0, selections.Select(s => s.Id), custom?.ConditionSettings),
                ReadConditions(custom?.Scope ?? 0, custom?.ConditionSettings));
        }).ToArray();
        var summary = new PermissionAssignmentSummary(roleRows.Count(r => r.Scope > 0), rows.Count(u => u.IsAllowed == true),
            rows.Count(u => u.IsAllowed == false), rows.Count(u => u.Scope > 0));
        IEnumerable<PermissionUserAssignment> query = filter switch {
            "direct" => rows.Where(u => u.IsAllowed.HasValue), "denied" => rows.Where(u => u.IsAllowed == false),
            "none" => rows.Where(u => u.Scope == AccessScopes.None),
            "own" => rows.Where(u => u.Scope == AccessScopes.Own),
            "allScope" => rows.Where(u => u.Scope == AccessScopes.All),
            "selected" => rows.Where(u => u.Scope == AccessScopes.SelectedUsers),
            "excluded" => rows.Where(u => u.Scope == AccessScopes.AllExceptSelectedUsers),
            "all" => rows, _ => rows.Where(u => u.Scope > 0)
        };
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(u => u.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || u.UserName.Contains(search, StringComparison.OrdinalIgnoreCase));
        // Order the complete filtered result before paging, not just the visible 25 users.
        var filtered = query.OrderByDescending(u => u.Scope > 0)
            .ThenByDescending(u => u.IsAllowed == true)
            .ThenBy(u => u.IsAllowed == false)
            .ThenBy(u => u.Name).ThenBy(u => u.Id).ToArray();
        var totalPages = Math.Max(1, (filtered.Length + 24) / 25);
        page = Math.Clamp(page, 1, totalPages);
        var key = new PermissionKey(permission.AccessEntity.Key, permission.Key);
        var catalog = PermissionRuleCatalog.BuiltIn;
        return new(permissionId, permission.Title, permission.AccessEntity.Key + "." + permission.Key, active, permission.SupportsScope,
            permission.SupportsScope && AccessScopes.SupportsSelectedOwners(permission.AccessEntity.Key), summary, roleRows,
            filtered.Skip((page - 1) * 25).Take(25).ToArray(), filtered.Length, page, totalPages,
            catalog.ConditionTypes(key), (permission.RuleSettings == null ? catalog :
                catalog.WithSettings(new Dictionary<PermissionKey, string> { [key] = permission.RuleSettings })).Find(key)?.DefaultGroups,
            permission.GrantToAllAccounts);
    }

    public async Task<PermissionGrantWriteResult> SavePermissionGrantAsync(PermissionGrantDraft draft, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () => {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (!await CanManageAccessInTransactionAsync(ct))
                return new PermissionGrantWriteResult(false, Forbidden: true);

            var permission = await db.AccessPermissions.AsNoTracking().Include(p => p.AccessEntity).SingleOrDefaultAsync(p => p.Id == draft.PermissionId, ct);
            if (permission == null) return new PermissionGrantWriteResult(false, NotFound: true);
            var key = new PermissionKey(permission.AccessEntity.Key, permission.Key);
            var allow = draft.Scope > 0 && (draft.TargetType == "role" || draft.IsAllowed == true);
            if (draft.Conditions is { } config &&
                (!allow || !PermissionRuleCatalog.BuiltIn.IsValidConfiguration(key, new(draft.Scope, config.Mode, config.Groups))))
                return new PermissionGrantWriteResult(false, Error: "شرایط تخصیص معتبر نیست.");
            var stored = PermissionAssignmentStorage.Write(draft.Conditions);
            if (stored?.Length > PermissionAssignmentStorage.MaxLength)
                return new PermissionGrantWriteResult(false, Error: "اندازه شرایط تخصیص بیش از حد مجاز است.");
            var selected = draft.SelectedUserIds ?? [];
            Guid historyId;
            if (draft.TargetType == "role")
            {
                if (!await db.Roles.AnyAsync(r => r.Id == draft.TargetId, ct)) return new PermissionGrantWriteResult(false, NotFound: true);
                var grant = await db.AccessRolePermissions.SingleOrDefaultAsync(g => g.RoleId == draft.TargetId && g.AccessPermissionId == draft.PermissionId, ct);
                if (GrantRevision(permission, "role", draft.TargetId, grant == null ? null : true, grant?.Scope ?? 0, [], grant?.ConditionSettings) != draft.ExpectedRevision)
                    return new PermissionGrantWriteResult(false, Conflict: true);
                historyId = await history.BeginAsync("SavePermissionGrant", actor.UserId, ct);
                if (draft.Scope == 0) { if (grant != null) db.AccessRolePermissions.Remove(grant); }
                else if (grant == null) db.AccessRolePermissions.Add(new AccessRolePermission { RoleId = draft.TargetId, AccessPermissionId = draft.PermissionId, Scope = draft.Scope, ConditionSettings = stored });
                else { grant.Scope = draft.Scope; if (draft.Conditions != null) grant.ConditionSettings = stored; }
            }
            else
            {
                if (!await db.Users.AnyAsync(u => u.Id == draft.TargetId && !u.OrganAdmin, ct)) return new PermissionGrantWriteResult(false, NotFound: true);
                var grant = await db.AccessUserPermissions.SingleOrDefaultAsync(g => g.UserId == draft.TargetId && g.AccessPermissionId == draft.PermissionId, ct);
                var members = await db.AccessUserScopeMembers.Where(m => m.UserId == draft.TargetId && m.AccessPermissionId == draft.PermissionId).ToListAsync(ct);
                if (GrantRevision(permission, "user", draft.TargetId, grant?.IsAllowed, grant?.Scope ?? 0, members.Select(m => m.TargetUserId), grant?.ConditionSettings) != draft.ExpectedRevision)
                    return new PermissionGrantWriteResult(false, Conflict: true);
                if (selected.Length > 0 && !await ValidateScopeUsersAsync(draft.TargetId, selected, ct))
                    return new PermissionGrantWriteResult(false, Error: "کاربران محدوده معتبر نیستند. فهرست را دوباره بررسی کنید.");
                historyId = await history.BeginAsync("SavePermissionGrant", actor.UserId, ct);
                db.AccessUserScopeMembers.RemoveRange(members.Where(m => !selected.Contains(m.TargetUserId)));
                if (!draft.IsAllowed.HasValue) { if (grant != null) db.AccessUserPermissions.Remove(grant); }
                else
                {
                    if (grant == null) db.AccessUserPermissions.Add(new AccessUserPermission { UserId = draft.TargetId, AccessPermissionId = draft.PermissionId, IsAllowed = draft.IsAllowed.Value, Scope = draft.Scope, ConditionSettings = stored });
                    else { grant.IsAllowed = draft.IsAllowed.Value; grant.Scope = draft.Scope; if (!allow || draft.Conditions != null) grant.ConditionSettings = stored; }
                    foreach (var id in selected.Except(members.Select(m => m.TargetUserId)))
                        db.AccessUserScopeMembers.Add(new AccessUserScopeMember { UserId = draft.TargetId, AccessPermissionId = draft.PermissionId, TargetUserId = id });
                }
            }
            await db.SaveChangesAsync(ct);
            await history.FinishAsync(historyId, succeeded: true, ct);
            await transaction.CommitAsync(ct);
            return new PermissionGrantWriteResult(true);
        });
    }
}
