#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Infrastructures.Sql.AccessCatalog.Policies;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>
/// Evaluates role union (widest scope wins), then replaces it with explicit
/// user override if present; explicit deny always wins.
/// Fail-closed for unknown/inactive permissions, users, and missing ownership.
/// This does NOT automatically enforce endpoints. Call it before each query/mutation.
/// </summary>
public sealed class AccessScopeService(UserContextDb users) : IAccessScopeService
{
    private readonly Dictionary<string, Task<AccessSnapshot>> snapshots = new(StringComparer.Ordinal);

    internal AccessScopeService Project(AccessSnapshot snapshot)
    {
        var projection = new AccessScopeService(users);
        projection.snapshots[snapshot.UserId] = Task.FromResult(snapshot);
        return projection;
    }

    public Task<AccessSnapshot> GetSnapshotAsync(string userId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        userId ??= "";
        if (!snapshots.TryGetValue(userId, out var pending))
            snapshots[userId] = pending = LoadOneAsync(userId, ct);
        return pending;
    }

    public async Task PreloadAsync(IEnumerable<string> userIds, CancellationToken ct)
    {
        foreach (var ids in userIds.Where(id => !string.IsNullOrWhiteSpace(id) && !snapshots.ContainsKey(id))
                     .Distinct(StringComparer.Ordinal).Chunk(250))
        {
            var loaded = await ReadSnapshotsAsync(users, ids, ct);
            foreach (var id in ids) snapshots.TryAdd(id, Task.FromResult(loaded[id]));
        }
    }

    // Compare with a fresh read before a command. Never replace the snapshot under already compiled rules.
    public async Task<bool> IsSnapshotCurrentAsync(string userId, CancellationToken ct)
    {
        if (!snapshots.TryGetValue(userId, out var previous)) return true;
        var original = await previous;
        return original.HasSameAuthority(await LoadOneAsync(userId, ct));
    }

    public Task<AccessSnapshot> ReadCurrentSnapshotAsync(string userId, CancellationToken ct) => LoadOneAsync(userId, ct);

    private async Task<AccessSnapshot> LoadOneAsync(string userId, CancellationToken ct) =>
        (await ReadSnapshotsAsync(users, [userId], ct))[userId];

    internal static async Task<Dictionary<string, AccessSnapshot>> ReadSnapshotsAsync(UserContextDb users, string[] ids, CancellationToken ct)
    {
        var result = new Dictionary<string, AccessSnapshot>(StringComparer.Ordinal);
        var actors = await users.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.IsEmployee, u.IsCustomer, u.IsSupplier, u.PersonId })
            .ToDictionaryAsync(u => u.Id, StringComparer.Ordinal, ct);
        foreach (var id in ids)
            if (!actors.ContainsKey(id)) result[id] = new(id, new(), new(), [], [], false, false, false, false);
        if (actors.Count == 0) return result;

        var permissions = await users.AccessPermissions.AsNoTracking()
            .Where(p => p.IsActive && p.AccessEntity.IsActive)
            .Select(p => new { p.Id, Entity = p.AccessEntity.Key, p.Key, p.SupportsScope, p.RuleSettings, p.GrantToAllAccounts }).ToListAsync(ct);
        var storedRules = permissions.Where(p => p.RuleSettings != null)
            .ToDictionary(p => new PermissionKey(p.Entity, p.Key), p => p.RuleSettings!);
        var catalog = PermissionRuleCatalog.BuiltIn.WithSettings(storedRules);
        var ruleSnapshot = new AccessRuleSnapshot(storedRules);
        var memberships = await (from membership in users.UserRoles.AsNoTracking()
            join role in users.Roles.AsNoTracking() on membership.RoleId equals role.Id
            join actor in users.Users.AsNoTracking() on membership.UserId equals actor.Id
            where ids.Contains(actor.Id)
            select new { UserId = actor.Id, RoleId = role.Id, role.Name }).ToListAsync(ct);
        var roleIds = memberships.Select(m => m.RoleId).Distinct().ToArray();
        var roleGrants = await (from grant in users.AccessRolePermissions.AsNoTracking()
            join role in users.Roles.AsNoTracking() on grant.RoleId equals role.Id
            where roleIds.Contains(role.Id)
            select new { RoleId = role.Id, grant.AccessPermissionId, grant.Scope, grant.ConditionSettings }).ToListAsync(ct);
        var overrides = await (from grant in users.AccessUserPermissions.AsNoTracking()
            join actor in users.Users.AsNoTracking() on grant.UserId equals actor.Id
            where ids.Contains(actor.Id)
            select new { UserId = actor.Id, grant.AccessPermissionId, grant.IsAllowed, grant.Scope, grant.ConditionSettings }).ToListAsync(ct);
        var members = await (from member in users.AccessUserScopeMembers.AsNoTracking()
            join target in users.Users.AsNoTracking() on member.TargetUserId equals target.Id into targets
            from target in targets.DefaultIfEmpty()
            join actor in users.Users.AsNoTracking() on member.UserId equals actor.Id
            where ids.Contains(actor.Id)
            select new { UserId = actor.Id, member.AccessPermissionId, member.TargetUserId,
                Eligible = target != null && target.IsEmployee && !target.OrganAdmin }).ToListAsync(ct);
        var rolesByUser = memberships.ToLookup(m => m.UserId, StringComparer.Ordinal);
        var overridesByUser = overrides.ToLookup(o => o.UserId, StringComparer.Ordinal);
        var grantsByRole = roleGrants.ToLookup(g => g.RoleId,
            g => (g.AccessPermissionId, Assignment: PermissionAssignmentStorage.Read(g.Scope, g.ConditionSettings)),
            StringComparer.Ordinal);
        var membersByUser = members.ToLookup(m => m.UserId, StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!actors.TryGetValue(id, out var actor)) continue;
            var roles = rolesByUser[id];
            var personal = overridesByUser[id].ToDictionary(o => o.AccessPermissionId);
            var grants = roles.SelectMany(role => grantsByRole[role.RoleId])
                .ToLookup(g => g.AccessPermissionId, g => g.Assignment);
            var selections = membersByUser[id].ToLookup(m => m.AccessPermissionId);
            var effective = new Dictionary<string, byte>(permissions.Count, StringComparer.Ordinal);
            var selected = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var conditional = new Dictionary<string, PermissionAssignment[]>(StringComparer.Ordinal);
            var recordConditions = new HashSet<string>(StringComparer.Ordinal);
            var subject = new PermissionSubject(actor.IsEmployee, actor.IsCustomer, actor.IsSupplier,
                !actor.IsEmployee && actor.IsCustomer && actor.PersonId.HasValue);
            foreach (var permission in permissions)
            {
                var permissionKey = new PermissionKey(permission.Entity, permission.Key);
                var key = permissionKey.ToString();
                personal.TryGetValue(permission.Id, out var custom);
                var personalAssignment = custom == null ? null : new PersonalPermissionAssignment(custom.IsAllowed,
                    PermissionAssignmentStorage.Read(custom.Scope, custom.ConditionSettings));
                var accountGrants = grants[permission.Id];
                if (permission.GrantToAllAccounts)
                    accountGrants = accountGrants.Append(new(AccessScopes.All, PermissionConditionMode.InheritDefault));
                var assignments = PermissionAssignmentRules.Resolve(permission.Entity, permission.SupportsScope,
                    accountGrants, personalAssignment).ToArray();
                var defaults = catalog.Find(permissionKey)?.DefaultGroups;
                var blocksRawScope = catalog.BlocksRawScope(permissionKey);
                if (blocksRawScope || assignments.Length > 0 && defaults is { Count: > 0 } ||
                    assignments.Any(assignment => assignment.Mode is not (PermissionConditionMode.InheritDefault or PermissionConditionMode.None) ||
                        assignment.Groups is { Count: > 0 }))
                {
                    conditional.Add(key, assignments);
                    var safeScope = catalog.ScopeWithoutRecordConditions(permissionKey, subject, assignments, out var requiresRecord);
                    if (requiresRecord || blocksRawScope || safeScope == AccessScopes.None && storedRules.ContainsKey(permissionKey))
                        recordConditions.Add(key);
                    effective.Add(key, blocksRawScope ? AccessScopes.None : safeScope);
                }
                else
                    effective.Add(key, assignments.Select(assignment => assignment.Scope).DefaultIfEmpty(AccessScopes.None).Max());
                if (selections.Contains(permission.Id))
                    selected.Add(key, selections[permission.Id].Select(m => m.TargetUserId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            }
            // Prevent scope-only readers from bypassing a conditioned View through another action.
            foreach (var permission in permissions)
            {
                var key = permission.Entity + "." + permission.Key;
                if (effective[key] != AccessScopes.None && recordConditions.Contains(permission.Entity + ".View"))
                {
                    conditional.TryAdd(key, [new(effective[key], PermissionConditionMode.InheritDefault)]);
                    effective[key] = AccessScopes.None;
                }
            }
            result[id] = new(id, effective, selected, membersByUser[id].Where(m => m.Eligible).Select(m => m.TargetUserId),
                roles.Select(role => role.Name).OfType<string>(), actor.IsEmployee, actor.IsCustomer, actor.IsSupplier,
                actor.PersonId.HasValue, actor.PersonId, conditional, ruleSnapshot);
        }
        return result;
    }

    public async Task<byte> GetEffectiveScopeAsync(string userId, string permissionKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(permissionKey)) return AccessScopes.None;
        var dot = permissionKey.IndexOf('.');
        if (dot <= 0 || dot == permissionKey.Length - 1 || permissionKey.IndexOf('.', dot + 1) >= 0)
            return AccessScopes.None;
        return (await GetSnapshotAsync(userId, ct)).Scope(permissionKey);
    }

    // Retained for callers expecting inclusive-only filtering: the exclusion scope
    // must never be mistaken for All by legacy callers.
    public async Task<Guid[]?> GetAllowedCustomerOwnerIdsAsync(
        string userId, string permissionKey, CancellationToken ct)
    {
        var filter = await GetCustomerOwnerAccessAsync(userId, permissionKey, ct);
        return filter.ExcludedOwnerIds.Length > 0 ? [] : filter.AllowedOwnerIds;
    }

    public async Task<CustomerOwnerAccess> GetCustomerOwnerAccessAsync(
        string userId, string permissionKey, CancellationToken ct)
    {
        if (!permissionKey.StartsWith("Customer.", StringComparison.Ordinal))
            return new([], []);
        var scope = await GetEffectiveScopeAsync(userId, permissionKey, ct);
        if (scope == AccessScopes.All) return new(null, []);
        if (scope == AccessScopes.None || !Guid.TryParse(userId, out var ownId))
            return new([], []);
        if (scope == AccessScopes.Own) return new([ownId], []);

        var snapshot = await GetSnapshotAsync(userId, ct);
        var selectedIds = snapshot.SelectedOwners(permissionKey);
        if (selectedIds.Length == 0 || selectedIds.Any(id => !Guid.TryParse(id, out _)))
            return new([], []); // corrupted or missing selection must fail closed
        var ids = selectedIds.Select(Guid.Parse).Distinct().ToArray();

        if (scope == AccessScopes.AllExceptSelectedUsers)
            return new(null, ids);
        if (scope != AccessScopes.SelectedUsers) return new([], []);

        var validTargetIds = selectedIds.Where(snapshot.IsEligibleOwner).ToArray();
        var allowed = validTargetIds.Select(Guid.Parse).Append(ownId).Distinct().ToArray();
        return new(allowed, []);
    }

    public Task<DealOwnerAccess> GetDealOwnerAccessAsync(
        string userId, string permissionKey, CancellationToken ct) =>
        permissionKey.StartsWith("Deal.", StringComparison.Ordinal)
            ? GetSingleOwnerAccessAsync(userId, permissionKey, ct)
            : Task.FromResult(new DealOwnerAccess([], []));

    public Task<DealOwnerAccess> GetDocumentOwnerAccessAsync(
        string userId, string permissionKey, CancellationToken ct) =>
        permissionKey.IndexOf('.') is var dot && dot > 0 &&
        AccessScopes.SupportsDocumentOwners(permissionKey[..dot])
            ? GetSingleOwnerAccessAsync(userId, permissionKey, ct)
            : Task.FromResult(new DealOwnerAccess([], []));

    private async Task<DealOwnerAccess> GetSingleOwnerAccessAsync(
        string userId, string permissionKey, CancellationToken ct)
    {
        var dot = permissionKey.IndexOf('.');
        var entity = permissionKey[..dot];
        var scope = await GetEffectiveScopeAsync(userId, permissionKey, ct);
        if (scope == AccessScopes.All) return new(null, []);
        if (scope == AccessScopes.None || !Guid.TryParse(userId, out _))
            return new([], []);
        if (scope == AccessScopes.Own) return new([userId], []);
        if (scope is not (AccessScopes.SelectedUsers or AccessScopes.AllExceptSelectedUsers))
            return new([], []);

        var snapshot = await GetSnapshotAsync(userId, ct);
        var selected = snapshot.SelectedOwners(permissionKey);
        // Empty, corrupt or self-referential exclusions must never widen access.
        if (selected.Length == 0 ||
            selected.Any(id => !Guid.TryParse(id, out _) ||
                               string.Equals(id, userId, StringComparison.OrdinalIgnoreCase)))
            return new([], []);
        var validEmployeeIds = selected.Where(snapshot.IsEligibleOwner).ToArray();
        if (validEmployeeIds.Length != selected.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            return new([], []);
        if (scope == AccessScopes.AllExceptSelectedUsers)
            return new(null, selected.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        return new(validEmployeeIds.Append(userId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), []);
    }

}
