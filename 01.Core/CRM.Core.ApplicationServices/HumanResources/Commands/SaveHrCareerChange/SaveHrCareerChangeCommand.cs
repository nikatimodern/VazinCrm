using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrCareerChange;

public sealed record SaveHrCareerChangeCommand(HrCareerChange Change) : ICommand<EmployeeSaveStatus>;

public sealed class SaveHrCareerChangeCommandHandler(IHrEmployeeAccess access, IHrCareerRepository repository)
    : ICommandHandler<SaveHrCareerChangeCommand, EmployeeSaveStatus>
{
    public async Task<EmployeeSaveStatus> HandleAsync(SaveHrCareerChangeCommand command, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        var change = command.Change;
        if (!rights.CanView || string.IsNullOrWhiteSpace(rights.ActorId) ||
            !rights.ViewEmployeeIds.Contains(change.EmployeeId) || !rights.EditEmployeeIds.Contains(change.EmployeeId) ||
            (change.ManagerId.HasValue && !rights.ViewEmployeeIds.Contains(change.ManagerId.Value)))
            return EmployeeSaveStatus.Denied;
        if (!Enum.IsDefined(change.Operation) || change.EffectiveDate == default)
            return EmployeeSaveStatus.Invalid;
        return await repository.SaveAsync(change, rights.ActorId, ct);
    }
}
