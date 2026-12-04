using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.Domain.Deals;
using CRM.Core.Domain.Deals.Repositories;

namespace CRM.Core.ApplicationServices.OverdueDeals.Queries.GetOverdueDealDetails;
public sealed record GetOverdueDealDetailsQuery(Guid Id) : IQuery<OverdueDealDetails?>;
public sealed class GetOverdueDealDetailsQueryHandler(IOverdueDealRepository repository)
    : IQueryHandler<GetOverdueDealDetailsQuery, OverdueDealDetails?>
{
    public Task<OverdueDealDetails?> HandleAsync(GetOverdueDealDetailsQuery request, CancellationToken ct) =>
        repository.GetDetailsAsync(request.Id, DateTime.Now.AddDays(-OverdueDealRules.OverdueAfterDays), ct);
}
