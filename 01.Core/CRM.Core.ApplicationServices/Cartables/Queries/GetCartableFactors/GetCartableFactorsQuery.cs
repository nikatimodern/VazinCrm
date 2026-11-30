using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
using CRM.Core.Domain.Cartables.Repositories;
using CRM.Core.Domain.Querying;
using CRM.Core.ApplicationServices.Cartables.Abstractions;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;

namespace CRM.Core.ApplicationServices.Cartables.Queries.GetCartableFactors;
public sealed record CartableFactorData(IList<Factor>? Factors, CRM.Core.Domain.ASettings.Entities.ASetting? Setting, IReadOnlyList<CartableExternalInvoiceGroup>? ExternalGroups = null, Guid? AutoOpenFactorId = null);
public sealed record GetCartableFactorsQuery(QueryFilterInput? Filter, Guid? CustomerId, bool IncludeExternal = false, bool ExportExcel = false) : IQuery<CartableFactorData>;
public sealed class GetCartableFactorsQueryHandler(ICartableRepository repository, CurrentActor actor, IApplicationDates dates, ICartableEffects effects, IDocumentReadAccess access) : IQueryHandler<GetCartableFactorsQuery, CartableFactorData>
{
    public async Task<CartableFactorData> HandleAsync(GetCartableFactorsQuery request, CancellationToken ct)
    {
        var current = await actor.GetAsync(ct);
        var filter = QueryFilterResolver.Resolve(request.Filter, dates);
        var scope = new CartableReadScope(current.User.Id, false, false, request.ExportExcel);
        var searchNumber = effects.ParseNumber(filter.Search);
        var factors = await repository.GetFactorsAsync(filter, request.CustomerId, scope, searchNumber, ct);
        IReadOnlyList<CartableExternalInvoiceGroup>? groups = null;
        Guid? autoOpenFactorId = null;
        if (request.IncludeExternal && await access.HasAsync("Factor", "ViewExternal", ct))
        {
            groups = await repository.GetExternalInvoiceGroupsAsync(filter, request.CustomerId, scope, searchNumber, ct);
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var mappedFactors = await repository.GetMappedFactorsByInvoiceNumberAsync(
                    filter, request.CustomerId, scope, 0, groups, ct);
                var directMatches = factors.ToList();
                factors = mappedFactors.Concat(directMatches)
                    .DistinctBy(f => f.Id).ToList();

                // Open only an unambiguous external-number match; retain all competing search results.
                if (searchNumber > 0 && mappedFactors.Count == 1
                    && directMatches.All(f => f.Id == mappedFactors[0].Id)
                    && !groups.Any(g => g.Unavailable))
                    autoOpenFactorId = mappedFactors[0].Id;
            }
        }

        return new(factors, await repository.GetSettingsAsync(ct), groups, autoOpenFactorId);
    }
}
