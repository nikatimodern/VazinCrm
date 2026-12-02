#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

/// <summary>One request's shared dependencies and resolved ownership; no entity dispatch lives here.</summary>
internal sealed class AccessPolicyContext(IAccessSubject subject, IAccessScopeService scopes,
    CRMContextDb database, UserContextDb users)
{
    public string UserId => subject.UserId;
    public IAccessScopeService Scopes => scopes;
    public CRMContextDb Database => database;
    private readonly Dictionary<string, Task<DealOwnerAccess>> owners = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task<CustomerOwnerAccess>> customerOwners = new(StringComparer.Ordinal);
    private Task<Guid?>? person;
    public Task<DealOwnerAccess> OwnersAsync(string permission, Func<Task<DealOwnerAccess>> resolve)
    {
        if (!owners.TryGetValue(permission, out var result)) owners[permission] = result = resolve();
        return result;
    }
    public Task<CustomerOwnerAccess> CustomerOwnersAsync(string permission, CancellationToken ct)
    {
        if (!customerOwners.TryGetValue(permission, out var result))
            customerOwners[permission] = result = scopes.GetCustomerOwnerAccessAsync(UserId, permission, ct);
        return result;
    }
    public Task<Guid?> ExternalPersonAsync(CancellationToken ct) => person ??= users.Users.AsNoTracking()
        .Where(user => user.Id == UserId && !user.IsEmployee && user.IsCustomer)
        .Select(user => user.PersonId).FirstOrDefaultAsync(ct);
}
