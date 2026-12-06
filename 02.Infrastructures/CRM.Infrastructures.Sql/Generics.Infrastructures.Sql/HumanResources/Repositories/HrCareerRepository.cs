using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.HumanResources.Entities;
using CRM.Core.Domain.HumanResources.Repositories;
using CRM.Framework.Domain;
using Generics.Infrastructures.Sql;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.HumanResources.Repositories;

public sealed class HrCareerRepository(CRMContextDb db, UserContextDb users) : IHrCareerRepository
{
    public Task<int> CountHistoryAsync(Guid employeeId, CancellationToken ct) =>
        db.HrEmployeeCareerEvents.AsNoTracking().CountAsync(x => x.EmployeeId == employeeId, ct);

    public async Task<IReadOnlyList<HrCareerHistoryItem>> GetHistoryAsync(Guid employeeId, int offset, int limit, CancellationToken ct,
        HrCareerHistorySort sort = HrCareerHistorySort.EffectiveNewest)
    {
        var events = db.HrEmployeeCareerEvents.AsNoTracking().Where(x => x.EmployeeId == employeeId);
        var ordered = sort switch
        {
            HrCareerHistorySort.EffectiveOldest => events.OrderBy(x => x.EffectiveDate).ThenBy(x => x.RecordedAtUtc),
            HrCareerHistorySort.RecordedNewest => events.OrderByDescending(x => x.RecordedAtUtc).ThenByDescending(x => x.EffectiveDate),
            HrCareerHistorySort.RecordedOldest => events.OrderBy(x => x.RecordedAtUtc).ThenBy(x => x.EffectiveDate),
            _ => events.OrderByDescending(x => x.EffectiveDate).ThenByDescending(x => x.RecordedAtUtc)
        };
        var records = await ordered.ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        if (records.Count == 0) return Array.Empty<HrCareerHistoryItem>();
        var ids = records.Select(x => x.RecordedByUserId).Distinct().ToArray();
        var names = await users.Users.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FirstName + " " + x.LastName, ct);
        return records.Select(x => new HrCareerHistoryItem(x.Kind, x.EffectiveDate, x.PreviousValue, x.NewValue,
            names.GetValueOrDefault(x.RecordedByUserId, x.RecordedByUserId), x.RecordedAtUtc)).ToArray();
    }

    public async Task<IReadOnlyList<HrOrganizationPerson>> GetPeopleAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct) =>
        await db.HrEmployeeProfiles.AsNoTracking().Where(x => !x.IsDeleted && employeeIds.Contains(x.Id))
            .OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
            .Select(x => new HrOrganizationPerson(x.Id, x.FirstName + " " + x.LastName, x.PersonnelCode)).ToListAsync(ct);

    public async Task<IReadOnlyList<HrChartMember>> GetChartAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken ct) =>
        await (from assignment in db.HrEmployeeAssignments.AsNoTracking()
               join employee in db.HrEmployeeProfiles on assignment.EmployeeId equals employee.Id
               join position in db.HrJobPositions on assignment.PositionId equals position.Id
               where employeeIds.Contains(employee.Id) && !employee.IsDeleted && !assignment.IsDeleted &&
                   assignment.IsPrimary && assignment.EffectiveFrom <= day &&
                   (assignment.EffectiveTo == null || assignment.EffectiveTo >= day)
               orderby employee.LastName, employee.FirstName
               select new HrChartMember(assignment.DepartmentId, employee.FirstName + " " + employee.LastName, position.Title,
                   db.HrEmployeeProfiles.Where(x => x.Id == assignment.ManagerEmployeeId && !x.IsDeleted && employeeIds.Contains(x.Id))
                       .Select(x => x.FirstName + " " + x.LastName).FirstOrDefault())).ToListAsync(ct);

    public async Task<HrCareerState> GetStateAsync(Guid employeeId, IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken ct)
    {
        if (employeeIds == null || !employeeIds.Contains(employeeId)) return null;
        var periods = db.HrEmploymentRecords.AsNoTracking().Where(x => !x.IsDeleted && x.EmployeeId == employeeId);
        var latest = await periods.OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
            .Select(x => new HrEmploymentState(x.StartDate, x.EndDate, x.EmploymentType, x.EndReason)).FirstOrDefaultAsync(ct);
        var current = await periods.Where(x => x.StartDate <= day && (x.EndDate == null || x.EndDate >= day))
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
            .Select(x => new HrEmploymentState(x.StartDate, x.EndDate, x.EmploymentType, x.EndReason)).FirstOrDefaultAsync(ct);
        var previouslyEmployed = await periods.AnyAsync(x => x.EndDate < day, ct);
        DateOnly? hireDate = null;
        if (current != null)
            hireDate = await periods.Where(x => x.StartDate <= current.StartDate &&
                !db.HrEmployeeCareerEvents.Any(e => e.EmployeeId == employeeId &&
                    e.Kind == EmployeeCareerEventKind.EmploymentTypeChanged && e.EffectiveDate == x.StartDate))
                .OrderByDescending(x => x.StartDate).Select(x => (DateOnly?)x.StartDate).FirstOrDefaultAsync(ct) ?? current.StartDate;

        var assignments = from assignment in db.HrEmployeeAssignments.AsNoTracking()
                          join unit in db.HrDepartments on assignment.DepartmentId equals unit.Id
                          join position in db.HrJobPositions on assignment.PositionId equals position.Id
                          where !assignment.IsDeleted && assignment.IsPrimary && assignment.EmployeeId == employeeId
                          select new
                          {
                              assignment.DepartmentId, assignment.PositionId, assignment.EffectiveFrom, assignment.EffectiveTo,
                              Department = unit.Name, Position = position.Title,
                              ManagerId = assignment.ManagerEmployeeId.HasValue && employeeIds.Contains(assignment.ManagerEmployeeId.Value)
                                  ? assignment.ManagerEmployeeId : null,
                              Manager = db.HrEmployeeProfiles.Where(x => x.Id == assignment.ManagerEmployeeId &&
                                  !x.IsDeleted && employeeIds.Contains(x.Id)).Select(x => x.FirstName + " " + x.LastName).FirstOrDefault(),
                              ManagerRestricted = assignment.ManagerEmployeeId.HasValue && !employeeIds.Contains(assignment.ManagerEmployeeId.Value)
                          };
        var latestAssignment = await assignments.OrderByDescending(x => x.EffectiveFrom)
            .Select(x => new HrAssignmentState(x.DepartmentId, x.PositionId, x.ManagerId, x.EffectiveFrom, x.EffectiveTo,
                x.Department, x.Position, x.Manager, x.ManagerRestricted)).FirstOrDefaultAsync(ct);
        var currentAssignment = await assignments.Where(x => x.EffectiveFrom <= day && (x.EffectiveTo == null || x.EffectiveTo >= day))
            .OrderByDescending(x => x.EffectiveFrom)
            .Select(x => new HrAssignmentState(x.DepartmentId, x.PositionId, x.ManagerId, x.EffectiveFrom, x.EffectiveTo,
                x.Department, x.Position, x.Manager, x.ManagerRestricted)).FirstOrDefaultAsync(ct);
        return new HrCareerState(current, latest, hireDate, previouslyEmployed, currentAssignment, latestAssignment);
    }

    public async Task<IReadOnlyList<string>> GetEmploymentTypesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct) =>
        await db.HrEmploymentRecords.AsNoTracking().Where(x => !x.IsDeleted && employeeIds.Contains(x.EmployeeId))
            .Select(x => x.EmploymentType).Distinct().OrderBy(x => x).ToListAsync(ct);

    public async Task<EmployeeSaveStatus> SaveAsync(HrCareerChange change, string actorId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            if (!await db.HrEmployeeProfiles.AnyAsync(x => x.Id == change.EmployeeId && !x.IsDeleted, ct))
                return EmployeeSaveStatus.NotFound;
            var status = change.Operation == HrCareerOperation.Assign
                ? await AssignAsync(change, actorId, ct)
                : await ChangeEmploymentAsync(change, actorId, ct);
            if (status != EmployeeSaveStatus.Saved) return status;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return status;
        }
        catch (ArgumentException) { return EmployeeSaveStatus.Invalid; }
        catch (InvalidOperationException) { return EmployeeSaveStatus.Invalid; }
        catch (DbUpdateConcurrencyException) { return EmployeeSaveStatus.Conflict; }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 or 1205 })
        { return EmployeeSaveStatus.Conflict; }
        catch (SqlException ex) when (ex.Number == 1205) { return EmployeeSaveStatus.Conflict; }
    }

    private async Task<EmployeeSaveStatus> ChangeEmploymentAsync(HrCareerChange change, string actor, CancellationToken ct)
    {
        var records = await db.HrEmploymentRecords.Where(x => x.EmployeeId == change.EmployeeId && !x.IsDeleted)
            .OrderByDescending(x => x.StartDate).ToListAsync(ct);
        var latest = records.FirstOrDefault();
        var day = change.EffectiveDate;
        switch (change.Operation)
        {
            case HrCareerOperation.Start when latest is null:
            case HrCareerOperation.Rehire when latest?.EndDate < day:
                AddEmployment(new EmploymentRecord(change.EmployeeId, day, change.EmploymentType), actor);
                Record(change, change.Operation == HrCareerOperation.Start ? EmployeeCareerEventKind.EmploymentStarted
                    : EmployeeCareerEventKind.Rehired, latest?.EmploymentType, change.EmploymentType, actor);
                Record(change, EmployeeCareerEventKind.EmploymentStatusChanged, latest == null ? "نامشخص" : "قطع همکاری", "شاغل", actor);
                break;
            case HrCareerOperation.End when latest != null && latest.EndDate == null && latest.StartDate <= day && day < DateOnly.MaxValue:
                latest.End(day, change.Reason);
                Stamp(latest, actor);
                Record(change, EmployeeCareerEventKind.EmploymentEnded, "شاغل", change.Reason, actor);
                Record(change with { EffectiveDate = day.AddDays(1) }, EmployeeCareerEventKind.EmploymentStatusChanged, "شاغل", "قطع همکاری", actor);
                break;
            case HrCareerOperation.ChangeType when latest != null && latest.EndDate == null &&
                latest.StartDate < day && !string.Equals(latest.EmploymentType, change.EmploymentType?.Trim(), StringComparison.Ordinal):
                AddEmployment(latest.ChangeType(day, change.EmploymentType), actor);
                Stamp(latest, actor);
                Record(change, EmployeeCareerEventKind.EmploymentTypeChanged, latest.EmploymentType, change.EmploymentType, actor);
                break;
            default:
                return EmployeeSaveStatus.Conflict;
        }
        return EmployeeSaveStatus.Saved;
    }

    private async Task<EmployeeSaveStatus> AssignAsync(HrCareerChange change, string actor, CancellationToken ct)
    {
        var day = change.EffectiveDate;
        var department = await db.HrDepartments.SingleOrDefaultAsync(x => x.Id == change.DepartmentId && x.IsEnabled && !x.IsDeleted, ct);
        var position = await db.HrJobPositions.SingleOrDefaultAsync(x => x.Id == change.PositionId && x.IsEnabled && !x.IsDeleted, ct);
        if (department is null || position is null || change.ManagerId == change.EmployeeId)
            return EmployeeSaveStatus.Invalid;
        var manager = await FindPersonAsync(change.ManagerId, ct);
        if (change.ManagerId.HasValue && manager == null) return EmployeeSaveStatus.Invalid;
        var assignments = await db.HrEmployeeAssignments.Where(x => !x.IsDeleted && x.IsPrimary &&
            (x.EffectiveTo == null || x.EffectiveTo >= day)).ToListAsync(ct);
        var previousRows = assignments.Where(x => x.EmployeeId == change.EmployeeId).ToArray();
        if (previousRows.Length > 1 || previousRows.Any(x => x.EffectiveFrom >= day || x.EffectiveTo.HasValue))
            return EmployeeSaveStatus.Conflict;
        var previous = previousRows.SingleOrDefault();
        if (previous != null && previous.DepartmentId == department.Id &&
            previous.PositionId == position.Id && previous.ManagerEmployeeId == change.ManagerId)
            return EmployeeSaveStatus.Conflict;
        if (change.ManagerId.HasValue && HasManagerCycle(assignments, change.EmployeeId, change.ManagerId.Value, day))
            return EmployeeSaveStatus.Invalid;
        if (previous != null)
        {
            previous.Close(day.AddDays(-1));
            Stamp(previous, actor);
        }
        var assignment = new EmployeeAssignment(change.EmployeeId, department.Id, position.Id, day, change.ManagerId);
        assignment.UserCreatorID = actor;
        Stamp(assignment, actor);
        db.HrEmployeeAssignments.Add(assignment);
        if (previous?.DepartmentId != department.Id)
        {
            var previousId = previous?.DepartmentId;
            var before = await db.HrDepartments.Where(x => x.Id == previousId).Select(x => x.Name)
                .FirstOrDefaultAsync(ct);
            Record(change, EmployeeCareerEventKind.DepartmentChanged, before, department.Name, actor);
        }
        if (previous?.PositionId != position.Id)
        {
            var previousId = previous?.PositionId;
            var before = await db.HrJobPositions.Where(x => x.Id == previousId).Select(x => x.Title).FirstOrDefaultAsync(ct);
            Record(change, EmployeeCareerEventKind.PositionChanged, before, position.Title, actor);
        }
        if (previous?.ManagerEmployeeId != change.ManagerId)
            Record(change, EmployeeCareerEventKind.ManagerChanged, await FindPersonAsync(previous?.ManagerEmployeeId, ct), manager, actor);
        return EmployeeSaveStatus.Saved;
    }

    internal static bool HasManagerCycle(IReadOnlyCollection<EmployeeAssignment> assignments, Guid employeeId, Guid managerId, DateOnly day)
    {
        var byEmployee = assignments.ToLookup(x => x.EmployeeId);
        var dates = assignments.Where(x => x.EffectiveFrom > day).Select(x => x.EffectiveFrom).Distinct().Append(day);
        foreach (var date in dates)
        {
            var visited = new HashSet<Guid> { employeeId };
            for (Guid? manager = managerId; manager.HasValue;)
            {
                if (!visited.Add(manager.Value)) return true;
                var parents = byEmployee[manager.Value].Where(x => x.EffectiveFrom <= date &&
                    (x.EffectiveTo == null || x.EffectiveTo >= date)).Take(2).ToArray();
                if (parents.Length > 1) return true;
                manager = parents.FirstOrDefault()?.ManagerEmployeeId;
            }
        }
        return false;
    }

    private Task<string> FindPersonAsync(Guid? id, CancellationToken ct) => id.HasValue
        ? db.HrEmployeeProfiles.Where(x => x.Id == id && !x.IsDeleted)
            .Select(x => x.FirstName + " " + x.LastName).SingleOrDefaultAsync(ct)
        : Task.FromResult<string>(null);

    private void AddEmployment(EmploymentRecord record, string actor)
    {
        record.UserCreatorID = actor;
        Stamp(record, actor);
        db.HrEmploymentRecords.Add(record);
    }

    private void Record(HrCareerChange change, EmployeeCareerEventKind kind, string previous, string current, string actor) =>
        db.HrEmployeeCareerEvents.Add(new EmployeeCareerEvent(change.EmployeeId, kind, change.EffectiveDate,
            previous, current, actor, DateTimeOffset.UtcNow));

    private static void Stamp(BaseEntity entity, string actor)
    {
        entity.UserModifyID = actor;
        entity.ModifyDate = DateTime.Now;
        entity.ModifyDateTxt = CRM.Framework.BaseServices.GetDateTimePersian();
    }
}
