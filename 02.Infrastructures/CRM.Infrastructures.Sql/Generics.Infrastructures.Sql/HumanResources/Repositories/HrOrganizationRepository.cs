using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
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

public sealed class HrOrganizationRepository(CRMContextDb db, UserContextDb users) : IHrOrganizationRepository
{
    public async Task<IReadOnlyDictionary<Guid, int>> CountAssignedPeopleAsync(HrOrganizationItemKind kind,
        IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken ct)
    {
        var counts = await db.HrEmployeeAssignments.AsNoTracking()
            .Where(x => !x.IsDeleted && x.IsPrimary && employeeIds.Contains(x.EmployeeId) &&
                x.EffectiveFrom <= day && (x.EffectiveTo == null || x.EffectiveTo >= day))
            .Select(x => new { ItemId = kind == HrOrganizationItemKind.Department ? x.DepartmentId : x.PositionId, x.EmployeeId })
            .Distinct()
            .GroupBy(x => x.ItemId)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        return counts;
    }

    public async Task<int> GetWarningDaysAsync(CancellationToken ct) =>
        Math.Clamp(await db.ASettings.AsNoTracking().OrderBy(x => x.Id).Select(x => (int?)x.HrContractWarningDays)
            .FirstOrDefaultAsync(ct) ?? 30, 0, 365);

    public async Task SaveWarningDaysAsync(int days, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var settings = await db.ASettings.OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
        if (settings == null)
        {
            settings = new CRM.Core.Domain.ASettings.Entities.ASetting();
            db.ASettings.Add(settings);
        }
        settings.HrContractWarningDays = days;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<HrOrganizationCatalog> GetCatalogAsync(CancellationToken ct)
    {
        var units = await db.HrDepartments.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.Name)
            .Select(x => new HrOrganizationItem(x.Id, x.Code, x.Name, x.ParentId, x.IsEnabled, EF.Property<byte[]>(x, "RowVersion")))
            .ToListAsync(ct);
        var positions = await db.HrJobPositions.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.Title)
            .Select(x => new HrOrganizationItem(x.Id, x.Code, x.Title, x.LegacyPositionId, x.IsEnabled, EF.Property<byte[]>(x, "RowVersion")))
            .ToListAsync(ct);
        var legacy = await users.BaseAdmins.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.PersianTitle)
            .Select(x => new HrLegacyPosition(x.Id, x.PersianTitle)).ToListAsync(ct);
        return new(units, positions, legacy);
    }

    public async Task<EmployeeSaveStatus> SaveAsync(HrOrganizationChange change, string actorId, DateOnly businessDate, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var code = change.Id.HasValue ? null : await NextCodeAsync(change.Kind, ct);
            if (!change.Id.HasValue && code is null) return EmployeeSaveStatus.Conflict;
            var status = change.Kind == HrOrganizationItemKind.Department
                ? await ChangeDepartmentAsync(change, code, actorId, businessDate, ct)
                : await ChangePositionAsync(change, code, actorId, businessDate, ct);
            if (status != EmployeeSaveStatus.Saved) return status;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return status;
        }
        catch (DbUpdateConcurrencyException) { return EmployeeSaveStatus.Conflict; }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 or 1205 })
        { return EmployeeSaveStatus.Conflict; }
        catch (SqlException ex) when (ex.Number == 1205) { return EmployeeSaveStatus.Conflict; }
    }

    private async Task<string> NextCodeAsync(HrOrganizationItemKind kind, CancellationToken ct)
    {
        // Allocate inside the save transaction, including inactive and deleted records.
        var sql = kind == HrOrganizationItemKind.Department
            ? "SELECT COALESCE(MAX(TRY_CONVERT(bigint, [Code])), CONVERT(bigint, 1000)) AS [Value] FROM [HrDepartments] WITH (UPDLOCK, HOLDLOCK)"
            : "SELECT COALESCE(MAX(TRY_CONVERT(bigint, [Code])), CONVERT(bigint, 1000)) AS [Value] FROM [HrJobPositions] WITH (UPDLOCK, HOLDLOCK)";
        var maximum = (await db.Database.SqlQueryRaw<long>(sql).ToListAsync(ct)).Single();
        return maximum == long.MaxValue ? null : (Math.Max(1000L, maximum) + 1).ToString(CultureInfo.InvariantCulture);
    }

    private async Task<EmployeeSaveStatus> ChangeDepartmentAsync(HrOrganizationChange change, string code, string actor, DateOnly day, CancellationToken ct)
    {
        var department = change.Id.HasValue
            ? await db.HrDepartments.SingleOrDefaultAsync(x => x.Id == change.Id && !x.IsDeleted, ct)
            : new Department(code, change.Name);
        if (department is null) return EmployeeSaveStatus.NotFound;
        if (!SetVersion(department, change)) return EmployeeSaveStatus.Conflict;
        var units = await db.HrDepartments.Where(x => !x.IsDeleted)
            .Select(x => new { x.Id, x.ParentId, x.IsEnabled }).ToDictionaryAsync(x => x.Id, ct);
        var visited = new HashSet<Guid> { department.Id };
        for (var parentId = change.RelatedId; parentId.HasValue;)
        {
            if (!visited.Add(parentId.Value) || !units.TryGetValue(parentId.Value, out var parent) ||
                (change.Enabled && !parent.IsEnabled)) return EmployeeSaveStatus.Invalid;
            parentId = parent.ParentId;
        }
        if (!change.Enabled && (units.Values.Any(x => x.ParentId == department.Id && x.IsEnabled) ||
            await db.HrEmployeeAssignments.AnyAsync(x => x.DepartmentId == department.Id && !x.IsDeleted &&
                (x.EffectiveTo == null || x.EffectiveTo >= day), ct))) return EmployeeSaveStatus.Conflict;
        department.Rename(change.Name);
        department.SetParent(change.RelatedId);
        department.SetEnabled(change.Enabled);
        if (!change.Id.HasValue) db.HrDepartments.Add(department);
        Stamp(department, change, actor);
        return EmployeeSaveStatus.Saved;
    }

    private async Task<EmployeeSaveStatus> ChangePositionAsync(HrOrganizationChange change, string code, string actor, DateOnly day, CancellationToken ct)
    {
        var position = change.Id.HasValue
            ? await db.HrJobPositions.SingleOrDefaultAsync(x => x.Id == change.Id && !x.IsDeleted, ct)
            : new JobPosition(code, change.Name);
        if (position is null) return EmployeeSaveStatus.NotFound;
        if (!SetVersion(position, change)) return EmployeeSaveStatus.Conflict;
        if (change.RelatedId.HasValue)
        {
            if (!await users.BaseAdmins.AnyAsync(x => x.Id == change.RelatedId && !x.IsDeleted, ct))
                return EmployeeSaveStatus.Invalid;
            if (await db.HrJobPositions.AnyAsync(x => x.Id != position.Id && !x.IsDeleted &&
                x.LegacyPositionId == change.RelatedId, ct)) return EmployeeSaveStatus.Conflict;
        }
        if (!change.Enabled && await db.HrEmployeeAssignments.AnyAsync(x => x.PositionId == position.Id && !x.IsDeleted &&
            (x.EffectiveTo == null || x.EffectiveTo >= day), ct)) return EmployeeSaveStatus.Conflict;
        position.Rename(change.Name);
        position.LinkLegacyPosition(change.RelatedId);
        position.SetEnabled(change.Enabled);
        if (!change.Id.HasValue) db.HrJobPositions.Add(position);
        Stamp(position, change, actor);
        return EmployeeSaveStatus.Saved;
    }

    private bool SetVersion(BaseEntity entity, HrOrganizationChange change)
    {
        if (!change.Id.HasValue) return true;
        var version = db.Entry(entity).Property<byte[]>("RowVersion");
        if (!version.CurrentValue.SequenceEqual(change.Version)) return false;
        version.OriginalValue = change.Version;
        return true;
    }

    private static void Stamp(BaseEntity entity, HrOrganizationChange change, string actor)
    {
        if (!change.Id.HasValue) entity.UserCreatorID = actor;
        entity.UserModifyID = actor;
        entity.ModifyDate = DateTime.Now;
        entity.ModifyDateTxt = CRM.Framework.BaseServices.GetDateTimePersian();
    }
}
