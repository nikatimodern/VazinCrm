using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.HumanResources.Services;

namespace CRM.Core.Domain.HumanResources.Repositories;

public enum EmployeeDirectorySort
{
    PersonnelCode,
    FirstName,
    LastName
}

public sealed record EmployeeDirectoryItem(Guid Id, string PersonnelCode, string FirstName, string LastName,
    string PersonImageUrl, EmployeeCurrentEmployment Employment, EmployeeCurrentAssignment Assignment);
public sealed record EmployeeCurrentEmployment(DateOnly StartDate, DateOnly? EndDate, string Type, DateOnly HireDate);
public sealed record EmployeeCurrentAssignment(string Department, string Position, string Manager);
public sealed record EmploymentHistoryItem(Guid Id, DateOnly StartDate, DateOnly? EndDate, string EmploymentType, string EndReason);
public sealed record EmployeeAssignmentItem(Guid Id, Guid DepartmentId, Guid PositionId, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    bool IsPrimary, string Department, string Position, string Manager);

// Employee IDs must come from a server-validated permission/scope decision, never
// directly from request input. An empty set grants no access. No unrestricted read.
public interface IEmployeeDirectoryReadRepository
{
    Task<IReadOnlyList<HrDirectoryIndicators>> GetIndicatorsAsync(IReadOnlyCollection<Guid> employeeIds,
        IReadOnlyCollection<Guid> contractEmployeeIds, DateOnly day, int warningDays, CancellationToken ct);
    Task<int> CountAsync(IReadOnlyCollection<Guid> employeeIds, string search, CancellationToken ct);
    Task<IReadOnlyList<EmployeeDirectoryItem>> SearchAsync(IReadOnlyCollection<Guid> authorizedEmployeeIds,
        string search, EmployeeDirectorySort sort, DateOnly businessDate, int offset, int limit, CancellationToken ct);
    Task<IReadOnlyList<EmploymentHistoryItem>> GetHistoryAsync(Guid employeeId,
        IReadOnlyCollection<Guid> authorizedEmployeeIds, int offset, int limit, CancellationToken ct);
    Task<IReadOnlyList<EmployeeAssignmentItem>> GetAssignmentsAsync(Guid employeeId,
        IReadOnlyCollection<Guid> authorizedEmployeeIds, int offset, int limit, CancellationToken ct);
}
