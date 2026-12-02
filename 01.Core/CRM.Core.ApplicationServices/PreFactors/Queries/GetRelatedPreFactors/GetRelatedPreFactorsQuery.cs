using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Accounts.Abstractions;
using CRM.Core.ApplicationServices.Customers.Abstractions;
using CRM.Core.ApplicationServices.Customers.Dtos;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.Customers.Repositories;

namespace CRM.Core.ApplicationServices.PreFactors.Queries.GetRelatedPreFactors;

public enum PreFactorListSource { CustomerProfile, Deal }

public sealed record GetRelatedPreFactorsQuery(Guid ParentId, PreFactorListSource Source, bool ShowDeleted = false)
    : IQuery<CustomerHtmlResult>;

/// <summary>Separate parent permissions, one scoped document query and rendering path.</summary>
public sealed class GetRelatedPreFactorsQueryHandler(
    ICustomerRepository repository, IDocumentAccess documents, IAccountUserRepository users,
    IAccountRequestContext context, ICustomerExternalRepository external, ICustomerPresentation presentation)
    : IQueryHandler<GetRelatedPreFactorsQuery, CustomerHtmlResult>
{
    public async Task<CustomerHtmlResult> HandleAsync(GetRelatedPreFactorsQuery request, CancellationToken ct)
    {
        if (request.ParentId == Guid.Empty || !Enum.IsDefined(request.Source)) return new(400);
        if (!await documents.HasViewAsync("PreFactor", ct)) return new(403);
        var canReadParent = request.Source switch
        {
            PreFactorListSource.CustomerProfile => await documents.CanCustomerAsync(request.ParentId, "View", ct),
            PreFactorListSource.Deal => await documents.CanDealAsync(request.ParentId, "View", ct),
            _ => false
        };
        if (!canReadParent) return new(403);

        var user = await users.FindByIdAsync(context.UserId, ct) ?? throw new UnauthorizedAccessException();
        var fromDeal = request.Source == PreFactorListSource.Deal;
        var setting = await repository.GetSettingsAsync(ct);
        var data = await repository.GetPreFactorsAsync(
            fromDeal ? null : request.ParentId, fromDeal ? request.ParentId : null,
            request.ShowDeleted && !(!user.IsEmployee && user.IsCustomer), ct);
        if (setting?.Sepidar == true)
        {
            var counts = await external.GetInvoiceCountsAsync(data, ct);
            if (counts != null)
                foreach (var item in data) item.CountFactorSepidar = counts.GetValueOrDefault(item.Id);
        }
        var supplyUsers = await users.GetInRoleAsync("کارشناس تامین", ct);
        return new(200, data.Count,
            await presentation.RenderPreFactorsAsync(data, supplyUsers, setting, fromDeal ? 4 : 1, ct));
    }
}
