#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.EndPoint.FrontEnd.Security;
using Microsoft.AspNetCore.Http;

namespace CRM.EndPoint.FrontEnd.Services.Access;

public sealed record ClientEntityAccess(string Revision, IReadOnlyDictionary<string, bool> Capabilities);
public sealed record ClientAccountType(bool IsEmployee, bool IsCustomer, bool IsSupplier, bool IsExternalCustomer);
public sealed record ClientAccessState(IReadOnlyDictionary<string, ClientEntityAccess> Entities,
    IReadOnlyList<string> Roles, ClientAccountType Account);

/// <summary>Presentation-only capabilities. Scope membership and authorization rules stay on the server.</summary>
public sealed class AccessClientState(IAccessScopeService scopes, DocumentAccessPolicy access, IHttpContextAccessor http)
{
    private Task<ClientAccessState>? state;
    public Task<ClientAccessState> GetAsync(CancellationToken ct) => state ??= ReadAsync(ct);

    private async Task<ClientAccessState> ReadAsync(CancellationToken ct)
    {
        var userId = http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        var snapshot = await scopes.GetSnapshotAsync(userId, ct);
        var entities = new Dictionary<string, ClientEntityAccess>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in snapshot.Permissions.GroupBy(p => p.Key[..p.Key.IndexOf('.')]))
        {
            var capabilities = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var permission in group)
            {
                var action = permission.Key[(permission.Key.IndexOf('.') + 1)..];
                capabilities["can" + action] = await access.HasCapabilityAsync(group.Key, action, ct);
            }
            // The general Accountancy read capability also includes independent payment-method View grants.
            if (group.Key == "Accountancy")
                capabilities["canView"] = await access.HasViewAsync("Accountancy", ct);
            entities[group.Key.ToLowerInvariant()] = new(snapshot.Revision(group.Key), capabilities);
        }
        var cartable = await access.GetCartableAccessAsync(ct);
        var dependencies = new[] { "PreFactor", "Factor", "Accountancy", "Check", "RequestAmount", "Payment", "Cashier", "Transfer", "Deal" };
        var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", dependencies.Select(key => entities.TryGetValue(key, out var entry) ? entry.Revision : snapshot.Revision(key))))));
        entities["cartable"] = new(revision, new Dictionary<string, bool> { ["canView"] = cartable.CanOpen });
        return new(entities, snapshot.Roles, new(snapshot.IsEmployee, snapshot.IsCustomer, snapshot.IsSupplier, snapshot.IsExternalCustomer));
    }
}
