using CRM.Core.ApplicationServices.HumanResources.Queries.GetEmployeeDirectory;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Services;

// Shared read path for the full-page fallback and the lightweight history fragment.
// The caller must resolve employee access before invoking this reader.
internal static class HrCareerHistoryReader
{
    internal static async Task<EmployeeDirectoryPage> ReadAsync(EmployeeDirectoryPage result,
        IReadOnlyCollection<Guid> employeeIds, IEmployeeDirectoryReadRepository directory, IHrCareerRepository career,
        int requestedPage, int requestedPageSize, HrCareerHistorySort requestedSort,
        int requestedEmploymentPage, int requestedAssignmentPage, CancellationToken ct)
    {
        if (result.Selected == null || !employeeIds.Contains(result.Selected.Id)) return result;
        var employeeId = result.Selected.Id;
        var pageSize = requestedPageSize is 0 or 10 or 20 or 25 or 50 or 100 ? requestedPageSize : 20;
        var sort = Enum.IsDefined(requestedSort) ? requestedSort : HrCareerHistorySort.EffectiveNewest;
        // The All option needs no separate count query.
        var count = pageSize == 0 ? 0 : await career.CountHistoryAsync(employeeId, ct);
        var totalPages = pageSize == 0 ? 1 : Math.Max(1, (count - 1) / pageSize + 1);
        var page = Math.Clamp(requestedPage, 1, totalPages);
        var history = await career.GetHistoryAsync(employeeId, (page - 1) * pageSize,
            pageSize == 0 ? int.MaxValue : pageSize, ct, sort);
        if (pageSize == 0) count = history.Count;

        const int summaryPageSize = 2;
        var employmentPage = Math.Clamp(requestedEmploymentPage, 1, 100000);
        var assignmentPage = Math.Clamp(requestedAssignmentPage, 1, 100000);
        // Keep these EF Core reads sequential: the repositories share a scoped DbContext.
        var periods = await directory.GetHistoryAsync(employeeId, employeeIds,
            (employmentPage - 1) * summaryPageSize, summaryPageSize + 1, ct);
        var assignments = await directory.GetAssignmentsAsync(employeeId, employeeIds,
            (assignmentPage - 1) * summaryPageSize, summaryPageSize + 1, ct);
        return result with
        {
            CareerHistory = history,
            EmploymentPeriods = periods.Take(summaryPageSize).ToArray(),
            AssignmentPeriods = assignments.Take(summaryPageSize).ToArray(),
            HistoryPage = page,
            HistoryPageSize = pageSize,
            HistorySort = sort,
            HistoryCount = count,
            HasNextHistoryPage = page < totalPages,
            EmploymentHistoryPage = employmentPage,
            AssignmentHistoryPage = assignmentPage,
            HasNextEmploymentHistoryPage = periods.Count > summaryPageSize,
            HasNextAssignmentHistoryPage = assignments.Count > summaryPageSize
        };
    }
}
