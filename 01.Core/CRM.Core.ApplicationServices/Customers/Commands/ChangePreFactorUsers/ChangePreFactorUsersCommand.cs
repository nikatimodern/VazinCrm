using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Customers.Abstractions;
using CRM.Core.ApplicationServices.Customers.Dtos;
using CRM.Core.ApplicationServices.Customers.Services;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Customers.Repositories;
using CRM.Core.Domain.Customers.Enum;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
namespace CRM.Core.ApplicationServices.Customers.Commands.ChangePreFactorUsers;

public sealed record ChangePreFactorUsersCommand(Guid PreFactorId, Guid? SalesUserId, Guid? SupplyUserId) : ICommand<CustomerMutationResult>;
public sealed class ChangePreFactorUsersCommandHandler(ICustomerRepository repository, IAccountUserRepository users, IDocumentReadAccess access) : ICommandHandler<ChangePreFactorUsersCommand, CustomerMutationResult>
{
    public async Task<CustomerMutationResult> HandleAsync(ChangePreFactorUsersCommand request, CancellationToken ct)
    {
        var pf = await repository.GetPreFactorAsync(request.PreFactorId, ct);
        if (pf == null) return new(404, "رکوردی یافت نشد!");
        var salesId = request.SalesUserId.GetValueOrDefault();
        var supplyId = request.SupplyUserId.GetValueOrDefault();
        if (salesId != Guid.Empty && !await access.CanChangePreFactorExpertAsync(pf.Id, "ChangeSalesExpert", ct)) return new(403);
        if (supplyId != Guid.Empty && !await access.CanChangePreFactorExpertAsync(pf.Id, "ChangeSupplyExpert", ct)) return new(403);
        if (salesId == Guid.Empty && supplyId == Guid.Empty) return new(400);
        var sales = salesId == Guid.Empty ? null : await users.FindByIdAsync(salesId.ToString(), ct);
        var supply = supplyId == Guid.Empty ? null : await users.FindByIdAsync(supplyId.ToString(), ct);
        if ((salesId != Guid.Empty && sales == null) || (supplyId != Guid.Empty && supply == null)) return new(400);
        if (sales != null && sales.Id != pf.UserCreatorID)
        {
            var candidates = pf.CustomerId.HasValue
                ? await repository.GetAssignedUsersAsync(pf.CustomerId.Value, ct)
                : await users.GetInRoleAsync("کارشناس فروش", ct);
            if (!candidates.Any(u => u.Id == sales.Id)) return new(400);
        }
        if (supply != null && !((await users.GetInRoleAsync("کارشناس تامین", ct)).Any(u => u.Id == supply.Id))) return new(400);
        await repository.ChangePreFactorUsersAsync(request.PreFactorId, sales, supply, ct);
        await repository.SaveChangesAsync(ct);
        return new(200);
    }
}
