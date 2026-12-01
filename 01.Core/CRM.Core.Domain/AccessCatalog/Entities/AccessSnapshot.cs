#nullable enable
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace CRM.Core.Domain.AccessCatalog.Entities;

/// <summary>One request's immutable effective grants. Owner selections never leave the server.</summary>
public sealed class AccessSnapshot
{
    public string UserId { get; }
    public bool IsEmployee { get; }
    public bool IsCustomer { get; }
    public bool IsSupplier { get; }
    public bool IsExternalCustomer { get; }
    public IReadOnlyDictionary<string, byte> Permissions { get; }
    public IReadOnlyList<string> Roles { get; }
    private readonly FrozenDictionary<string, string[]> selections;
    private readonly FrozenSet<string> eligibleOwners;

    public AccessSnapshot(string userId, Dictionary<string, byte> permissions,
        Dictionary<string, string[]> selections, IEnumerable<string> eligibleOwners,
        IEnumerable<string> roles, bool isEmployee, bool isCustomer, bool isSupplier, bool hasPerson)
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
    }

    public byte Scope(string key) => Permissions.GetValueOrDefault(key, AccessScopes.None);
    public string[] SelectedOwners(string key) => selections.TryGetValue(key, out var ids) ? ids.ToArray() : [];
    public bool IsEligibleOwner(string id) => eligibleOwners.Contains(id);

    public string Revision(string entity)
    {
        var text = new StringBuilder();
        text.Append(IsEmployee).Append('|').Append(IsCustomer).Append('|').Append(IsSupplier).Append('|').Append(IsExternalCustomer);
        foreach (var p in Permissions.Where(p => p.Key.StartsWith(entity + ".", StringComparison.Ordinal)).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            text.Append('|').Append(p.Key).Append(':').Append(p.Value);
            if (p.Value is not (AccessScopes.SelectedUsers or AccessScopes.AllExceptSelectedUsers)) continue;
            foreach (var id in SelectedOwners(p.Key).OrderBy(id => id, StringComparer.OrdinalIgnoreCase))
                text.Append(':').Append(id.ToUpperInvariant()).Append('=').Append(IsEligibleOwner(id));
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
