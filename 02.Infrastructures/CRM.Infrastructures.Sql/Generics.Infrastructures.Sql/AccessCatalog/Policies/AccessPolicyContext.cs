#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

/// <summary>One request's shared dependencies and resolved ownership; no entity dispatch lives here.</summary>
internal sealed class AccessPolicyContext(IAccessSubject subject, IAccessScopeService scopes,
    CRMContextDb database)
{
    private readonly string userId = subject.UserId;
    public string UserId => userId == subject.UserId ? userId : throw new UnauthorizedAccessException();
    public IAccessScopeService Scopes => scopes;
    public CRMContextDb Database => database;
    internal AccessPolicyContext Project(AccessSnapshot snapshot) =>
        new(subject, ((AccessScopeService)scopes).Project(snapshot), database);
    private readonly Dictionary<string, Task<DealOwnerAccess>> owners = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task<CustomerOwnerAccess>> customerOwners = new(StringComparer.Ordinal);
    public Task<DealOwnerAccess> OwnersAsync(string permission, Func<Task<DealOwnerAccess>> resolve)
    {
        _ = UserId;
        if (!owners.TryGetValue(permission, out var result)) owners[permission] = result = resolve();
        return result;
    }
    public Task<CustomerOwnerAccess> CustomerOwnersAsync(string permission, CancellationToken ct)
    {
        _ = UserId;
        if (!customerOwners.TryGetValue(permission, out var result))
            customerOwners[permission] = result = scopes.GetCustomerOwnerAccessAsync(UserId, permission, ct);
        return result;
    }
    public async Task<Guid?> ExternalPersonAsync(CancellationToken ct) =>
        (await Scopes.GetSnapshotAsync(UserId, ct)).ExternalPersonId;
}
