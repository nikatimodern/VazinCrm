using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.HumanResources.Repositories;
using CRM.Core.Domain.HumanResources.Entities;
using CRM.Core.Domain.HumanResources.Services;
using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.HumanResources.Repositories;

public sealed class EmployeeDirectoryReadRepository(CRMContextDb db, UserContextDb users) : IEmployeeDirectoryReadRepository
{
    public async Task<IReadOnlyList<HrDirectoryIndicators>> GetIndicatorsAsync(IReadOnlyCollection<Guid> employeeIds,
        IReadOnlyCollection<Guid> contractEmployeeIds, DateOnly day, int warningDays, CancellationToken ct)
    {
        var warningEnd = day.AddDays(warningDays);
        var visibleContracts = db.HrEmploymentContracts.AsNoTracking()
            .Where(x => !x.IsDeleted && contractEmployeeIds.Contains(x.EmployeeId));
        var validContracts = visibleContracts.Where(x => x.StartDate <= day && (x.EndDate == null || x.EndDate >= day) &&
            (x.Status == EmploymentContractStatus.Approved ||
             (x.Status == EmploymentContractStatus.Terminated && x.TerminatedOn > day)));
        var employment = db.HrEmploymentRecords.Where(x => !x.IsDeleted && x.StartDate <= day);
        var assignments = from assignment in db.HrEmployeeAssignments
                          join unit in db.HrDepartments on assignment.DepartmentId equals unit.Id
                          join position in db.HrJobPositions on assignment.PositionId equals position.Id
                          where assignment.IsPrimary && !assignment.IsDeleted && assignment.EffectiveFrom <= day
                              && (assignment.EffectiveTo == null || assignment.EffectiveTo >= day)
                              && unit.IsEnabled && !unit.IsDeleted && position.IsEnabled && !position.IsDeleted
                          select assignment;
        return await db.HrEmployeeProfiles.AsNoTracking().Where(x => !x.IsDeleted && employeeIds.Contains(x.Id))
            .Select(x => new HrDirectoryIndicators(x.Id,
                employment.Any(e => e.EmployeeId == x.Id && (e.EndDate == null || e.EndDate >= day)),
                employment.Any(e => e.EmployeeId == x.Id && e.EndDate < day),
                contractEmployeeIds.Contains(x.Id),
                validContracts.Any(c => c.EmployeeId == x.Id),
                visibleContracts.Any(c => c.EmployeeId == x.Id && c.Status == EmploymentContractStatus.Approved && c.EndDate < day),
                validContracts.Any(c => c.EmployeeId == x.Id && c.EndDate != null && c.EndDate <= warningEnd &&
                    !visibleContracts.Any(next => next.EmployeeId == x.Id && next.Id != c.Id &&
                        next.Status == EmploymentContractStatus.Approved && next.StartDate > day &&
                        next.StartDate <= c.EndDate.Value.AddDays(1) &&
                        (next.EndDate == null || next.EndDate > c.EndDate))),
                assignments.Any(a => a.EmployeeId == x.Id),
                visibleContracts.Any(c => c.EmployeeId == x.Id),
                visibleContracts.Any(c => c.EmployeeId == x.Id && c.Status == EmploymentContractStatus.Draft),
                visibleContracts.Any(c => c.EmployeeId == x.Id && c.Status == EmploymentContractStatus.Cancelled),
                visibleContracts.Any(c => c.EmployeeId == x.Id && c.Status == EmploymentContractStatus.Terminated && c.TerminatedOn <= day),
                visibleContracts.Any(c => c.EmployeeId == x.Id && c.Status == EmploymentContractStatus.Approved && c.StartDate > day)))
            .ToListAsync(ct);
    }

    public Task<int> CountAsync(IReadOnlyCollection<Guid> employeeIds, string search, CancellationToken ct) =>
        Search(employeeIds, search).CountAsync(ct);

    private IQueryable<EmployeeProfile> Search(IReadOnlyCollection<Guid> employeeIds, string search)
    {
        var term = search?.Trim();
        var query = db.HrEmployeeProfiles.AsNoTracking().Where(x => !x.IsDeleted && employeeIds.Contains(x.Id));
        if (string.IsNullOrEmpty(term)) return query;

        // Match every word against the permitted searchable fields so a full
        // name is searchable as well as either individual name or personnel code.
        foreach (var word in term.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
        {
            var codeTerm = string.Concat(word.Select(c => c switch
            {
                >= '\u06F0' and <= '\u06F9' => (char)('0' + c - '\u06F0'),
                >= '\u0660' and <= '\u0669' => (char)('0' + c - '\u0660'),
                _ => c
            }));
            query = query.Where(x => x.PersonnelCode.Contains(word) || x.PersonnelCode.Contains(codeTerm) ||
                x.FirstName.Contains(word) || x.LastName.Contains(word));
        }
        return query;
    }

    public async Task<IReadOnlyList<EmployeeDirectoryItem>> SearchAsync(IReadOnlyCollection<Guid> authorizedEmployeeIds,
        string search, EmployeeDirectorySort sort, DateOnly businessDate, int offset, int limit, CancellationToken ct)
    {
        if (authorizedEmployeeIds is null || authorizedEmployeeIds.Count == 0) return Array.Empty<EmployeeDirectoryItem>();
        var ids = authorizedEmployeeIds.Distinct().ToArray();
        var query = Search(ids, search);
        var ordered = sort switch
        {
            EmployeeDirectorySort.FirstName => query.OrderBy(x => x.FirstName).ThenBy(x => x.LastName),
            EmployeeDirectorySort.LastName => query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName),
            _ => query.OrderBy(x => x.PersonnelCode)
        };
        var profiles = await ordered.ThenBy(x => x.Id)
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 100))
            .Select(x => new
            {
                x.Id, x.PersonnelCode, x.FirstName, x.LastName, x.AppUserId,
                Employment = db.HrEmploymentRecords
                    .Where(record => record.EmployeeId == x.Id && !record.IsDeleted && record.StartDate <= businessDate)
                    .OrderByDescending(record => record.EndDate == null || record.EndDate >= businessDate)
                    .ThenByDescending(record => record.StartDate).ThenBy(record => record.Id)
                    .Select(record => new EmployeeCurrentEmployment(record.StartDate, record.EndDate, record.EmploymentType,
                        db.HrEmploymentRecords.Where(start => !start.IsDeleted && start.EmployeeId == x.Id &&
                            start.StartDate <= record.StartDate && !db.HrEmployeeCareerEvents.Any(change =>
                                change.EmployeeId == x.Id && change.Kind == EmployeeCareerEventKind.EmploymentTypeChanged &&
                                change.EffectiveDate == start.StartDate))
                            .OrderByDescending(start => start.StartDate).Select(start => (DateOnly?)start.StartDate)
                            .FirstOrDefault() ?? record.StartDate))
                    .FirstOrDefault(),
                Assignment = (from assignment in db.HrEmployeeAssignments
                              join department in db.HrDepartments on assignment.DepartmentId equals department.Id
                              join position in db.HrJobPositions on assignment.PositionId equals position.Id
                              where assignment.EmployeeId == x.Id && !assignment.IsDeleted && assignment.IsPrimary
                                  && assignment.EffectiveFrom <= businessDate
                                  && (assignment.EffectiveTo == null || assignment.EffectiveTo >= businessDate)
                                  && !department.IsDeleted && department.IsEnabled && !position.IsDeleted && position.IsEnabled
                              orderby assignment.EffectiveFrom descending, assignment.Id
                              select new EmployeeCurrentAssignment(department.Name, position.Title,
                                  db.HrEmployeeProfiles.Where(manager => manager.Id == assignment.ManagerEmployeeId
                                      && !manager.IsDeleted && ids.Contains(manager.Id))
                                  .Select(manager => manager.FirstName + " " + manager.LastName).FirstOrDefault()))
                    .FirstOrDefault()
            }).ToListAsync(ct);
        var accountIds = profiles.Where(x => x.AppUserId != null).Select(x => x.AppUserId).Distinct().ToArray();
        var photos = accountIds.Length == 0
            ? new Dictionary<string, string>()
            : await users.Users.AsNoTracking().Where(x => accountIds.Contains(x.Id))
                .Select(x => new { x.Id, x.PersonImageUrl })
                .ToDictionaryAsync(x => x.Id, x => x.PersonImageUrl, ct);
        return profiles.Select(x => new EmployeeDirectoryItem(x.Id, x.PersonnelCode, x.FirstName, x.LastName,
            x.AppUserId != null && photos.TryGetValue(x.AppUserId, out var imageUrl) ? imageUrl : null,
            x.Employment, x.Assignment)).ToArray();
    }

    public async Task<IReadOnlyList<EmploymentHistoryItem>> GetHistoryAsync(Guid employeeId,
        IReadOnlyCollection<Guid> authorizedEmployeeIds, int offset, int limit, CancellationToken ct)
    {
        if (employeeId == Guid.Empty || authorizedEmployeeIds is null || !authorizedEmployeeIds.Contains(employeeId))
            return Array.Empty<EmploymentHistoryItem>();
        return await (from history in db.HrEmploymentRecords.AsNoTracking()
                      join employee in db.HrEmployeeProfiles.AsNoTracking() on history.EmployeeId equals employee.Id
                      where history.EmployeeId == employeeId && !history.IsDeleted && !employee.IsDeleted
                      orderby history.StartDate descending, history.Id
                      select new EmploymentHistoryItem(history.Id, history.StartDate, history.EndDate, history.EmploymentType, history.EndReason))
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 100)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EmployeeAssignmentItem>> GetAssignmentsAsync(Guid employeeId,
        IReadOnlyCollection<Guid> authorizedEmployeeIds, int offset, int limit, CancellationToken ct)
    {
        if (employeeId == Guid.Empty || authorizedEmployeeIds is null || !authorizedEmployeeIds.Contains(employeeId))
            return Array.Empty<EmployeeAssignmentItem>();
        return await (from assignment in db.HrEmployeeAssignments.AsNoTracking()
                      join employee in db.HrEmployeeProfiles.AsNoTracking() on assignment.EmployeeId equals employee.Id
                      join department in db.HrDepartments on assignment.DepartmentId equals department.Id
                      join position in db.HrJobPositions on assignment.PositionId equals position.Id
                      where assignment.EmployeeId == employeeId && !assignment.IsDeleted && !employee.IsDeleted
                      orderby assignment.EffectiveFrom descending, assignment.Id
                      select new EmployeeAssignmentItem(assignment.Id, assignment.DepartmentId, assignment.PositionId,
                          assignment.EffectiveFrom, assignment.EffectiveTo, assignment.IsPrimary, department.Name, position.Title,
                          db.HrEmployeeProfiles.Where(manager => manager.Id == assignment.ManagerEmployeeId &&
                              !manager.IsDeleted && authorizedEmployeeIds.Contains(manager.Id))
                              .Select(manager => manager.FirstName + " " + manager.LastName).FirstOrDefault()))
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 100)).ToListAsync(ct);
    }
}
