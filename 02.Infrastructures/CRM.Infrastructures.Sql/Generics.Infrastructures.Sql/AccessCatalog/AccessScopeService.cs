#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>
/// Evaluates role union (widest scope wins), then replaces it with explicit
/// user override if present; explicit deny always wins.
/// Fail-closed for unknown/inactive permissions, users, and missing ownership.
/// This does NOT automatically enforce endpoints. Call it before each query/mutation.
/// </summary>
public sealed class AccessScopeService(UserContextDb users, CRMContextDb crm) : IAccessScopeService
{
    private readonly System.Collections.Generic.Dictionary<string, Task<AccessSnapshot>> snapshots = new(StringComparer.Ordinal);

    public Task<AccessSnapshot> GetSnapshotAsync(string userId, CancellationToken ct)
    {
        if (!snapshots.TryGetValue(userId ?? "", out var pending))
            snapshots[userId ?? ""] = pending = LoadSnapshotAsync(userId ?? "", ct);
        return pending;
    }

    private async Task<AccessSnapshot> LoadSnapshotAsync(string userId, CancellationToken ct)
    {
        var actor = await users.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.IsEmployee, u.IsCustomer, u.IsSupplier, u.PersonId }).SingleOrDefaultAsync(ct);
        if (actor == null)
            return new(userId, new(), new(), [], [], false, false, false, false);
        var permissions = await users.AccessPermissions.AsNoTracking()
            .Where(p => p.IsActive && p.AccessEntity.IsActive)
            .Select(p => new { p.Id, Entity = p.AccessEntity.Key, p.Key, p.SupportsScope }).ToListAsync(ct);
        var roleGrants = await (from membership in users.UserRoles.AsNoTracking()
            join grant in users.AccessRolePermissions.AsNoTracking() on membership.RoleId equals grant.RoleId
            where membership.UserId == userId
            select new { grant.AccessPermissionId, grant.Scope }).ToListAsync(ct);
        var overrides = await users.AccessUserPermissions.AsNoTracking().Where(p => p.UserId == userId)
            .Select(p => new { p.AccessPermissionId, p.IsAllowed, p.Scope }).ToDictionaryAsync(p => p.AccessPermissionId, ct);
        var members = await (from member in users.AccessUserScopeMembers.AsNoTracking()
            join target in users.Users.AsNoTracking() on member.TargetUserId equals target.Id into targets
            from target in targets.DefaultIfEmpty()
            where member.UserId == userId
            select new { member.AccessPermissionId, member.TargetUserId, Eligible = target != null && target.IsEmployee && !target.OrganAdmin }).ToListAsync(ct);
        var roles = await (from membership in users.UserRoles.AsNoTracking()
            join role in users.Roles.AsNoTracking() on membership.RoleId equals role.Id
            where membership.UserId == userId
            select role.Name).ToListAsync(ct);
        var grantsByPermission = roleGrants.ToLookup(p => p.AccessPermissionId);
        var membersByPermission = members.ToLookup(p => p.AccessPermissionId);
        var effective = new System.Collections.Generic.Dictionary<string, byte>(StringComparer.Ordinal);
        var selected = new System.Collections.Generic.Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var p in permissions)
        {
            var key = p.Entity + "." + p.Key;
            overrides.TryGetValue(p.Id, out var custom);
            effective[key] = AccessGrantRules.Resolve(p.Entity, p.SupportsScope,
                grantsByPermission[p.Id].Select(grant => grant.Scope), custom?.IsAllowed, custom?.Scope ?? AccessScopes.None);
            selected[key] = membersByPermission[p.Id].Select(m => m.TargetUserId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        return new(userId, effective, selected, members.Where(m => m.Eligible).Select(m => m.TargetUserId),
            roles.OfType<string>(), actor.IsEmployee, actor.IsCustomer, actor.IsSupplier, actor.PersonId.HasValue);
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

    public async Task<bool> CanAccessDealAsync(
        string userId, string permissionKey, Guid dealId, CancellationToken ct)
    {
        if (dealId == Guid.Empty || !permissionKey.StartsWith("Deal.", StringComparison.Ordinal))
            return false;
        var filter = await GetDealOwnerAccessAsync(userId, permissionKey, ct);
        if (filter.AllowedOwnerIds is { Length: 0 }) return false;
        var query = crm.Deals.AsNoTracking().Where(x => x.Id == dealId);
        if (filter.AllowedOwnerIds is { } allowed)
            query = query.Where(x => allowed.Contains(x.UserCreatorID));
        if (filter.ExcludedOwnerIds.Length > 0)
        {
            var excluded = filter.ExcludedOwnerIds;
            query = query.Where(x => !excluded.Contains(x.UserCreatorID));
        }
        return await query.AnyAsync(ct);
    }

    public async Task<bool> CanAccessCustomerAsync(
        string userId, string permissionKey, Guid customerId, CancellationToken ct)
    {
        if (customerId == Guid.Empty || !permissionKey.StartsWith("Customer.", StringComparison.Ordinal))
            return false;
        var filter = await GetCustomerOwnerAccessAsync(userId, permissionKey, ct);
        var allowed = filter.AllowedOwnerIds;
        var excluded = filter.ExcludedOwnerIds;
        if (allowed is { Length: 0 }) return false;
        if (allowed is null && excluded.Length == 0) return true;

        // Separate query shapes so EF never has to translate a null-array Contains.
        // Any excluded owner's assignment blocks this person, even if shared.
        if (allowed is null)
            return await crm.Customers.AsNoTracking().AnyAsync(c =>
                c.Id == customerId &&
                !crm.UserCustomers.Any(link => link.CustomerId == c.Id &&
                                               excluded.Contains(link.UserId)), ct);
        if (excluded.Length == 0)
            return await crm.UserCustomers.AsNoTracking().AnyAsync(link =>
                link.CustomerId == customerId && allowed.Contains(link.UserId), ct);
        return await crm.UserCustomers.AsNoTracking().AnyAsync(link =>
            link.CustomerId == customerId && allowed.Contains(link.UserId) &&
            !crm.UserCustomers.Any(blocked => blocked.CustomerId == customerId &&
                                              excluded.Contains(blocked.UserId)), ct);
    }
}
