#nullable enable
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CRM.Core.Domain.AccessCatalog.Policies;

namespace CRM.Core.Domain.AccessCatalog.Entities;

/// <summary>One request's immutable effective grants. Owner selections never leave the server.</summary>
public sealed class AccessSnapshot
{
    public string UserId { get; }
    public bool IsEmployee { get; }
    public bool IsCustomer { get; }
    public bool IsSupplier { get; }
    public bool IsExternalCustomer { get; }
    public PermissionSubject Subject => new(IsEmployee, IsCustomer, IsSupplier, IsExternalCustomer);
    public Guid? ExternalPersonId { get; }
    public IReadOnlyDictionary<string, byte> Permissions { get; }
    public IReadOnlyList<string> Roles { get; }
    private readonly FrozenDictionary<string, string[]> selections;
    private readonly FrozenSet<string> eligibleOwners;
    private readonly FrozenDictionary<string, PermissionAssignment[]> assignments;
    public AccessRuleSnapshot Rules { get; }

    public AccessSnapshot(string userId, Dictionary<string, byte> permissions,
        Dictionary<string, string[]> selections, IEnumerable<string> eligibleOwners,
        IEnumerable<string> roles, bool isEmployee, bool isCustomer, bool isSupplier, bool hasPerson, Guid? personId = null,
        Dictionary<string, PermissionAssignment[]>? assignments = null,
        AccessRuleSnapshot? rules = null)
    {
        UserId = userId;
        Permissions = permissions.ToFrozenDictionary(StringComparer.Ordinal);
        this.selections = selections.ToFrozenDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.Ordinal);
        this.eligibleOwners = eligibleOwners.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        Roles = Array.AsReadOnly(roles.OrderBy(r => r, StringComparer.Ordinal).ToArray());
        IsEmployee = isEmployee;
        IsCustomer = isCustomer;
        IsSupplier = isSupplier;
        IsExternalCustomer = !isEmployee && isCustomer && hasPerson;
        ExternalPersonId = IsExternalCustomer ? personId : null;
        this.assignments = (assignments ?? new()).ToFrozenDictionary(StringComparer.Ordinal);
        Rules = rules ?? AccessRuleSnapshot.Empty;
    }

    public byte Scope(string key) => Permissions.GetValueOrDefault(key, AccessScopes.None);
    public IReadOnlyList<PermissionAssignment>? AssignmentBranches(string key) => assignments.GetValueOrDefault(key);

    public AccessSnapshot ProjectScopes(string key, byte scope, string? viewKey = null, byte viewScope = AccessScopes.None)
    {
        var permissions = Permissions.ToDictionary(StringComparer.Ordinal);
        if (viewKey != null) permissions[viewKey] = viewScope;
        permissions[key] = scope;
        return new(UserId, permissions, selections.ToDictionary(StringComparer.Ordinal), eligibleOwners, Roles,
            IsEmployee, IsCustomer, IsSupplier, IsExternalCustomer, ExternalPersonId,
            assignments.Where(pair => pair.Key != key && pair.Key != viewKey).ToDictionary(StringComparer.Ordinal), Rules);
    }

    public string[] SelectedOwners(string key) => selections.TryGetValue(key, out var ids) ? ids.ToArray() : [];
    public bool IsEligibleOwner(string id) => eligibleOwners.Contains(id);

    public bool HasSameAuthority(AccessSnapshot current)
    {
        if (UserId != current.UserId || IsEmployee != current.IsEmployee || IsSupplier != current.IsSupplier ||
            IsCustomer != current.IsCustomer || IsExternalCustomer != current.IsExternalCustomer ||
            ExternalPersonId != current.ExternalPersonId || Permissions.Count != current.Permissions.Count ||
            assignments.Count != current.assignments.Count || Rules.Revision != current.Rules.Revision ||
            !Roles.SequenceEqual(current.Roles, StringComparer.Ordinal)) return false;

        foreach (var (key, scope) in Permissions)
        {
            if (!current.Permissions.TryGetValue(key, out var actual) || scope != actual) return false;
            if (AssignmentRevision(key) != current.AssignmentRevision(key)) return false;
            if (!HasSelectedScope(key, scope)) continue;
            var before = SelectedOwners(key);
            var after = current.SelectedOwners(key);
            if (before.Length != after.Length || !before.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(after) ||
                before.Any(id => IsEligibleOwner(id) != current.IsEligibleOwner(id))) return false;
        }
        return true;
    }

    private string? AssignmentRevision(string key) => assignments.TryGetValue(key, out var branches)
        ? string.Join("|", branches.Select(branch => JsonSerializer.Serialize(branch)).Distinct().Order(StringComparer.Ordinal)) : null;

    private bool HasSelectedScope(string key, byte scope) =>
        scope is AccessScopes.SelectedUsers or AccessScopes.AllExceptSelectedUsers ||
        assignments.GetValueOrDefault(key)?.Any(branch => branch.Scope is AccessScopes.SelectedUsers or AccessScopes.AllExceptSelectedUsers) == true;

    public string Revision(string entity)
    {
        var text = new StringBuilder();
        text.Append(IsEmployee).Append('|').Append(IsCustomer).Append('|').Append(IsSupplier).Append('|').Append(IsExternalCustomer)
            .Append('|').Append(Rules.Revision);
        foreach (var p in Permissions.Where(p => p.Key.StartsWith(entity + ".", StringComparison.Ordinal)).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            text.Append('|').Append(p.Key).Append(':').Append(p.Value).Append(':').Append(AssignmentRevision(p.Key));
            if (!HasSelectedScope(p.Key, p.Value)) continue;
            foreach (var id in SelectedOwners(p.Key).OrderBy(id => id, StringComparer.OrdinalIgnoreCase))
                text.Append(':').Append(id.ToUpperInvariant()).Append('=').Append(IsEligibleOwner(id));
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}

public sealed class AccessRuleSnapshot
{
    internal static readonly AccessRuleSnapshot Empty = new(new Dictionary<PermissionKey, string>());
    public IReadOnlyDictionary<PermissionKey, string> Settings { get; }
    public string Revision { get; }

    public AccessRuleSnapshot(IReadOnlyDictionary<PermissionKey, string> settings)
    {
        Settings = settings.ToFrozenDictionary();
        Revision = Settings.Count == 0 ? "" : Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            Settings.OrderBy(pair => pair.Key.Entity, StringComparer.Ordinal).ThenBy(pair => pair.Key.Action, StringComparer.Ordinal)
                .Select(pair => new { pair.Key, pair.Value }))));
    }
}
