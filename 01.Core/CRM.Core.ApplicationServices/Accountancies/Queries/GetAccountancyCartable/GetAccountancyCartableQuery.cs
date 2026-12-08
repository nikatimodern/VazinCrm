using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Accountancies.Repositories;
using CRM.Core.Domain.Cartables.Enums;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Enum;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Querying;
using CRM.Core.ApplicationServices.Accountancies.Abstractions;
using CRM.Core.ApplicationServices.Accountancies.Dtos;

namespace CRM.Core.ApplicationServices.Accountancies.Queries.GetAccountancyCartable;
public sealed record GetAccountancyCartableQuery(string? Search, CartableEnum Cartable, int Type, PayTypeEnum? PayType, AcEnum? AccType = null, int? Page = null, QueryFilterInput? Filter = null) : IQuery<object>;
public sealed class GetAccountancyCartableQueryHandler(IAccountancyRepository repository, CurrentActor actor, IAccountancyEffects effects, IApplicationDates dates) : IQueryHandler<GetAccountancyCartableQuery, object>
{
    public async Task<object> HandleAsync(GetAccountancyCartableQuery request, CancellationToken ct)
    {
        var current = await actor.GetAsync(ct);
        var data = await repository.GetCartableAsync(request.Search, effects.ParseNumber(request.Search), request.Cartable, request.Type, request.PayType, ct, request.AccType, request.Page, QueryFilterResolver.Resolve(request.Filter, dates));
        var model = new PaymentPartialData
        {
            Items = data.Items,
            PassType = request.Cartable == CartableEnum.کارشناس_تامین ? 56 : 55,
            IsCustomer = !current.User.IsEmployee && current.User.IsCustomer,
            UserId = current.User.Id
        };
        return new
        {
            html = await effects.RenderPaymentsAsync(model, ct),
            count = data.Items.Count,
            filterCounts = data.FilterCounts,
            page = data.Page,
            pageSize = data.PageSize,
            totalCount = data.TotalCount
        };
    }
}

public sealed record ExportCartableInvoicesQuery(QueryFilterInput Filter, int Type, PayTypeEnum? PayType) : IQuery<List<Accountancy>>;
public sealed class ExportCartableInvoicesQueryHandler(IAccountancyRepository repository, IAccountancyEffects effects, IApplicationDates dates)
    : IQueryHandler<ExportCartableInvoicesQuery, List<Accountancy>>
{
    public async Task<List<Accountancy>> HandleAsync(ExportCartableInvoicesQuery request, CancellationToken ct)
    {
        var result = await repository.GetCartableAsync(request.Filter.Search, effects.ParseNumber(request.Filter.Search),
            CartableEnum.کارشناس_مالی, request.Type, request.PayType, ct,
            filter: QueryFilterResolver.Resolve(request.Filter, dates), exportExcel: true);
        return result.Items;
    }
}
