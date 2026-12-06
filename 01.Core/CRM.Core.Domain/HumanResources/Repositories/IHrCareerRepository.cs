using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.HumanResources.Entities;

namespace CRM.Core.Domain.HumanResources.Repositories;

public enum HrCareerOperation { Start = 1, End, Rehire, ChangeType, Assign }
public sealed record HrCareerChange(Guid EmployeeId, HrCareerOperation Operation, DateOnly EffectiveDate,
    string EmploymentType, string Reason, Guid? DepartmentId, Guid? PositionId, Guid? ManagerId);

public enum HrCareerHistorySort { EffectiveNewest, EffectiveOldest, RecordedNewest, RecordedOldest }

public interface IHrCareerRepository
{
    Task<HrCareerState> GetStateAsync(Guid employeeId, IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken ct);
    Task<IReadOnlyList<string>> GetEmploymentTypesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct);
    Task<EmployeeSaveStatus> SaveAsync(HrCareerChange change, string actorId, CancellationToken ct);
    Task<IReadOnlyList<HrCareerHistoryItem>> GetHistoryAsync(Guid employeeId, int offset, int limit, CancellationToken ct,
        HrCareerHistorySort sort = HrCareerHistorySort.EffectiveNewest);
    Task<int> CountHistoryAsync(Guid employeeId, CancellationToken ct);
    Task<IReadOnlyList<HrOrganizationPerson>> GetPeopleAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct);
    Task<IReadOnlyList<HrChartMember>> GetChartAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken ct);
}

public sealed record HrOrganizationPerson(Guid Id, string Name, string Code);
public sealed record HrChartMember(Guid DepartmentId, string Name, string Position, string Manager);
public sealed record HrCareerHistoryItem(EmployeeCareerEventKind Kind, DateOnly EffectiveDate,
    string PreviousValue, string NewValue, string RecordedBy, DateTimeOffset RecordedAtUtc = default);

public sealed record HrEmploymentState(DateOnly StartDate, DateOnly? EndDate, string Type, string EndReason);
public sealed record HrAssignmentState(Guid DepartmentId, Guid PositionId, Guid? ManagerId, DateOnly EffectiveFrom,
    DateOnly? EffectiveTo, string Department, string Position, string Manager, bool ManagerRestricted);
public sealed record HrCareerState(HrEmploymentState CurrentEmployment, HrEmploymentState LatestEmployment,
    DateOnly? HireDate, bool PreviouslyEmployed, HrAssignmentState CurrentAssignment, HrAssignmentState LatestAssignment);
