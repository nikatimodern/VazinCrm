using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetEmployeeDirectory;
using CRM.Core.ApplicationServices.HumanResources.Services;
using CRM.Core.Domain.HumanResources.Repositories;
using CRM.Core.Domain.HumanResources.Services;

namespace CRM.Core.ApplicationServices.HumanResources.Queries.GetHrCareerHistory;

public sealed record GetHrCareerHistoryQuery(Guid EmployeeId, string Search, int Page, int PageSize,
    EmployeeDirectorySort Sort, HrDirectoryFilter Filter, int HistoryPage, int HistoryPageSize,
    HrCareerHistorySort HistorySort, int EmploymentHistoryPage, int AssignmentHistoryPage)
    : IQuery<EmployeeDirectoryPage?>;

public sealed class GetHrCareerHistoryQueryHandler(IHrEmployeeAccess access, IEmployeeProfileRepository profiles,
    IEmployeeDirectoryReadRepository directory, IHrCareerRepository career)
    : IQueryHandler<GetHrCareerHistoryQuery, EmployeeDirectoryPage?>
{
    public async Task<EmployeeDirectoryPage?> HandleAsync(GetHrCareerHistoryQuery query, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        if (!rights.CanView || string.IsNullOrWhiteSpace(rights.ActorId) || !rights.ViewEmployeeIds.Contains(query.EmployeeId))
            return null;
        var employee = await profiles.GetAsync(query.EmployeeId, rights.ViewEmployeeIds, ct);
        if (employee == null) return null;

        // Only the employee header and history are required; do not query directory statistics,
        // candidates, contracts, organization catalogs or editor data.
        var search = query.Search?.Trim() ?? "";
        if (search.Length > 100) search = search[..100];
        var result = new EmployeeDirectoryPage(true, false, false, false, search, Math.Max(1, query.Page), false,
            [], employee, [], [], false, false, false, false, null, 1, false, false, false, false)
        {
            Sort = Enum.IsDefined(query.Sort) ? query.Sort : EmployeeDirectorySort.PersonnelCode,
            Filter = Enum.IsDefined(query.Filter) ? query.Filter : HrDirectoryFilter.All,
            PageSize = query.PageSize is 0 or 10 or 20 or 25 or 50 or 100 ? query.PageSize : 20
        };
        return await HrCareerHistoryReader.ReadAsync(result, rights.ViewEmployeeIds, directory, career,
            query.HistoryPage, query.HistoryPageSize, query.HistorySort, query.EmploymentHistoryPage, query.AssignmentHistoryPage, ct);
    }
}
