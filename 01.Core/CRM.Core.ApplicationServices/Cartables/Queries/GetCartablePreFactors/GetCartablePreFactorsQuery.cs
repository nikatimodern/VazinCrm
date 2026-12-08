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

namespace CRM.Core.ApplicationServices.Cartables.Queries.GetCartablePreFactors;
public sealed record GetCartablePreFactorsQuery(QueryFilterInput? Filter, bool ExportExcel = false, bool PrepareLegacyDetails = true,
    CartablePreFactorListOptions? ListOptions = null) : IQuery<CartablePreFactors>;
public sealed class GetCartablePreFactorsQueryHandler(ICartableRepository repository, CurrentActor actor, IApplicationDates dates, ICartableEffects effects) : IQueryHandler<GetCartablePreFactorsQuery, CartablePreFactors>
{
    public async Task<CartablePreFactors> HandleAsync(GetCartablePreFactorsQuery request, CancellationToken ct)
    {
        var current = await actor.GetAsync(ct);
        var filter = QueryFilterResolver.Resolve(request.Filter, dates);
        var scope = new CartableReadScope(current.User.Id, false, false, request.ExportExcel);
        var searchNumber = effects.ParseNumber(filter.Search);
        if (request.ListOptions is { } options)
        {
            var page = await repository.GetPreFactorPageAsync(filter, scope, searchNumber, options, ct);
            return new(page.Data, await repository.GetSettingsAsync(ct)) { Page = page };
        }
        var factors = await repository.GetPreFactorsAsync(filter, scope, searchNumber, ct);
        if (!request.ExportExcel && request.PrepareLegacyDetails) await effects.FillPreFactorDetailsAsync(factors, ct);
        return new(factors, await repository.GetSettingsAsync(ct));
    }
}
