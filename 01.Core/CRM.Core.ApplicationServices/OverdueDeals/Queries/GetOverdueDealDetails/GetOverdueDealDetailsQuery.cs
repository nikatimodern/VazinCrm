using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
using CRM.Core.Domain.Deals;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.Deals.Repositories;
using CRM.Core.Domain.Querying;

namespace CRM.Core.ApplicationServices.OverdueDeals.Queries.GetOverdueDealDetails;
public sealed record GetOverdueDealDetailsQuery(Guid Id, string[]? AllowedOwnerIds = null, string[]? ExcludedOwnerIds = null,
    bool ScopeEnforced = false) : IQuery<OverdueDealDetails?>;
public sealed class GetOverdueDealDetailsQueryHandler(IOverdueDealRepository repository, CurrentActor actor, IAccessScopeService scopes) : IQueryHandler<GetOverdueDealDetailsQuery, OverdueDealDetails?>
{
    public async Task<OverdueDealDetails?> HandleAsync(GetOverdueDealDetailsQuery request, CancellationToken ct)
    {
        var current = await actor.GetAsync(ct);
        var scope = await scopes.GetDealOwnerAccessAsync(current.User.Id, "Deal.ViewOverdue", ct);
        const bool own = false;
        return await repository.GetDetailsAsync(request.Id, DateTime.Now.AddDays(-OverdueDealRules.OverdueAfterDays), own, current.User.Id, ct, scope.AllowedOwnerIds, scope.ExcludedOwnerIds, true);
    }
}
