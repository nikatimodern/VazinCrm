using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Customers.Abstractions;
using CRM.Core.ApplicationServices.Customers.Dtos;
using CRM.Core.ApplicationServices.Customers.Services;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.Customers.Repositories;
using CRM.Core.Domain.Customers.Enum;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
namespace CRM.Core.ApplicationServices.Customers.Queries.GetCustomerCards;

public sealed record GetCustomerCardsQuery(int Skip, int Take, int RoleType, int Juridical, bool? ReadAllOverride = null, Guid[]? AllowedOwnerIds = null, Guid[]? ExcludedOwnerIds = null) : IQuery<CustomerListResult>;
public sealed class GetCustomerCardsQueryHandler(ICustomerRepository repository, CustomerAccess access) : IQueryHandler<GetCustomerCardsQuery, CustomerListResult>
{
    public async Task<CustomerListResult> HandleAsync(GetCustomerCardsQuery request, CancellationToken ct)
    {
        var identity = await access.GetAsync(ct);
        var scope = await access.GetScopeAsync(identity, "View", ct);
        var readAll = scope is AccessScopes.All or AccessScopes.AllExceptSelectedUsers;
        var owners = await access.GetOwnerFilterAsync(identity, "View", ct);
        return new(await repository.GetListAsync(new(request.Skip, request.Take, request.RoleType, request.Juridical, AllowedOwnerIds: owners.AllowedOwnerIds,
            ExcludedOwnerIds: owners.ExcludedOwnerIds), identity.User.Id, readAll, ct), identity.CanManage);
    }
}
