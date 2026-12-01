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
            var view = snapshot.Scope(group.Key + ".View") > 0;
            var capabilities = group.ToDictionary(p => "can" + p.Key[(p.Key.IndexOf('.') + 1)..],
                p => p.Value > 0 && (view || p.Key == "Factor.ViewExternal"), StringComparer.Ordinal);
            if (snapshot.IsExternalCustomer && group.Key is "Customer" or "PreFactor" or "Factor")
                capabilities["canView"] = true;
            entities[group.Key.ToLowerInvariant()] = new(snapshot.Revision(group.Key), capabilities);
        }
        // Dashboard widgets have source-permission dependencies; reuse their SSR rules.
        if (entities.TryGetValue("dashboard", out var dashboard))
        {
            var capabilities = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var key in dashboard.Capabilities.Keys)
                capabilities[key] = await DashboardAccess.CanAsync(access, http.HttpContext!.User, key[3..], ct);
            entities["dashboard"] = dashboard with { Capabilities = capabilities };
        }
        var cartable = await access.GetCartableAccessAsync(ct);
        var dependencies = new[] { "PreFactor", "Factor", "Accountancy", "Check", "RequestAmount", "Transfer", "Deal" };
        var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", dependencies.Select(snapshot.Revision)))));
        entities["cartable"] = new(revision, new Dictionary<string, bool> { ["canView"] = cartable.CanOpen });
        return new(entities, snapshot.Roles, new(snapshot.IsEmployee, snapshot.IsCustomer, snapshot.IsSupplier, snapshot.IsExternalCustomer));
    }
}
