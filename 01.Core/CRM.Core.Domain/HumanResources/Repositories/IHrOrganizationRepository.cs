using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CRM.Core.Domain.HumanResources.Repositories;

public enum HrOrganizationItemKind { Department = 1, Position = 2 }

public sealed record HrOrganizationItem(Guid Id, string Code, string Name, Guid? RelatedId, bool Enabled, byte[] Version);
public sealed record HrLegacyPosition(Guid Id, string Name);
public sealed record HrOrganizationCatalog(IReadOnlyList<HrOrganizationItem> Departments,
    IReadOnlyList<HrOrganizationItem> Positions, IReadOnlyList<HrLegacyPosition> LegacyPositions);
public sealed record HrOrganizationChange(HrOrganizationItemKind Kind, Guid? Id, string Code, string Name,
    Guid? RelatedId, bool Enabled, byte[] Version);

public interface IHrOrganizationRepository
{
    Task<int> GetWarningDaysAsync(CancellationToken ct);
    Task SaveWarningDaysAsync(int days, CancellationToken ct);
    Task<HrOrganizationCatalog> GetCatalogAsync(CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, int>> CountAssignedPeopleAsync(HrOrganizationItemKind kind,
        IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken ct);
    Task<EmployeeSaveStatus> SaveAsync(HrOrganizationChange change, string actorId, DateOnly businessDate, CancellationToken ct);
}
