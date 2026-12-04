using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Deals;
using CRM.Core.Domain.Deals.Repositories;

namespace CRM.Core.ApplicationServices.OverdueDeals.Queries.CanFilterOverdueCreators;

public sealed record CanFilterOverdueCreatorsQuery : IQuery<bool>;

public sealed class CanFilterOverdueCreatorsQueryHandler(IOverdueDealRepository repository, IAccessSubject subject)
    : IQueryHandler<CanFilterOverdueCreatorsQuery, bool>
{
    public Task<bool> HandleAsync(CanFilterOverdueCreatorsQuery query, CancellationToken ct) =>
        subject.IsAuthenticated && !string.IsNullOrWhiteSpace(subject.UserId)
            ? repository.HasOtherCreatorsAsync(subject.UserId, DateTime.Now.AddDays(-OverdueDealRules.OverdueAfterDays), ct)
            : Task.FromResult(false);
}
