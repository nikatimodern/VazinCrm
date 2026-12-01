using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.Domain.Querying;
using CRM.Core.Domain.RequestAmounts.Repositories;

namespace CRM.Core.ApplicationServices.RequestAmounts.Queries.GetRequestPaymentsTable;

public sealed record GetRequestPaymentsTableQuery(Guid Id, TableRequest Table) : IQuery<RequestPaymentsTable>;
public sealed class GetRequestPaymentsTableQueryHandler(IRequestAmountRepository repository)
    : IQueryHandler<GetRequestPaymentsTableQuery, RequestPaymentsTable>
{
    public Task<RequestPaymentsTable> HandleAsync(GetRequestPaymentsTableQuery request, CancellationToken ct) =>
        repository.GetPaymentsTableAsync(request.Id, request.Table, ct);
}
