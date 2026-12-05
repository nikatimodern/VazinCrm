using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.ApplicationServices.HumanResources.Services;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Queries.GetHrOrganizationPage;

public enum HrOrganizationPageKind { Departments, Positions, Chart, Settings }

public sealed record GetHrOrganizationPageQuery(HrOrganizationPageKind Kind, string? Search = null)
    : IQuery<HrOrganizationPage?>;

public sealed record HrOrganizationPage(HrOrganizationPageKind Kind, string Search)
{
    public HrOrganizationCatalog Catalog { get; init; } = new([], [], []);
    public IReadOnlyList<HrOrganizationItem> Items { get; init; } = [];
    public IReadOnlyList<HrChartMember> Chart { get; init; } = [];
    public IReadOnlyDictionary<Guid, int> AssignedPeople { get; init; } = new Dictionary<Guid, int>();
    public int WarningDays { get; init; } = 30;
}

public sealed class GetHrOrganizationPageQueryHandler(IHrEmployeeAccess access, IHrOrganizationRepository organization,
    IHrCareerRepository career) : IQueryHandler<GetHrOrganizationPageQuery, HrOrganizationPage?>
{
    public async Task<HrOrganizationPage?> HandleAsync(GetHrOrganizationPageQuery query, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        if (!rights.CanView || !rights.CanCreate || string.IsNullOrWhiteSpace(rights.ActorId)) return null;
        var term = query.Search?.Trim() ?? "";
        if (term.Length > 100) term = term[..100];
        var page = new HrOrganizationPage(query.Kind, term);
        if (query.Kind == HrOrganizationPageKind.Settings)
            return page with { WarningDays = await organization.GetWarningDaysAsync(ct) };
        var catalog = await organization.GetCatalogAsync(ct);
        var day = HrBusinessDate.Today();
        if (query.Kind == HrOrganizationPageKind.Chart)
            return page with { Catalog = catalog, Chart = await career.GetChartAsync(rights.ViewEmployeeIds, day, ct) };
        var departments = query.Kind == HrOrganizationPageKind.Departments;
        var items = departments ? catalog.Departments : catalog.Positions;
        return page with
        {
            Catalog = catalog,
            Items = term.Length == 0 ? items : items.Where(x =>
                x.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Code.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray(),
            AssignedPeople = await organization.CountAssignedPeopleAsync(
                departments ? HrOrganizationItemKind.Department : HrOrganizationItemKind.Position, rights.ViewEmployeeIds, day, ct)
        };
    }
}
