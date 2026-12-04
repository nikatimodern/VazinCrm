using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.Deals;
using CRM.Core.Domain.Deals.Repositories;
using CRM.Core.Domain.Querying;

namespace CRM.Core.ApplicationServices.OverdueDeals.Queries.GetOverdueDeals;
public sealed record GetOverdueDealsQuery(QueryFilterInput Filter, DateTime? Start, DateTime? End, string? SortBy,
    string? SortDirection, bool WithFollowUp) : IQuery<OverdueDealsResult>;
public sealed class GetOverdueDealsQueryHandler(IOverdueDealRepository repository, IApplicationDates dates)
    : IQueryHandler<GetOverdueDealsQuery, OverdueDealsResult>
{
    public Task<OverdueDealsResult> HandleAsync(GetOverdueDealsQuery request, CancellationToken ct)
    {
        var now = DateTime.Now;
        return repository.GetListAsync(QueryFilterResolver.Resolve(request.Filter, dates),
            new(now, now.AddDays(-OverdueDealRules.OverdueAfterDays), request.Start, request.End,
                request.SortBy, request.SortDirection, request.WithFollowUp), ct);
    }
}
