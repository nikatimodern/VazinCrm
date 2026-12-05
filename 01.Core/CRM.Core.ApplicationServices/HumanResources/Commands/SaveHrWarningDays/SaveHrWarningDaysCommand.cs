using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrWarningDays;

public sealed record SaveHrWarningDaysCommand(int Days) : ICommand<EmployeeSaveStatus>;

public sealed class SaveHrWarningDaysCommandHandler(IHrEmployeeAccess access, IHrOrganizationRepository repository)
    : ICommandHandler<SaveHrWarningDaysCommand, EmployeeSaveStatus>
{
    public async Task<EmployeeSaveStatus> HandleAsync(SaveHrWarningDaysCommand command, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        if (!rights.CanView || !rights.CanCreate || string.IsNullOrWhiteSpace(rights.ActorId)) return EmployeeSaveStatus.Denied;
        if (command.Days is < 0 or > 365) return EmployeeSaveStatus.Invalid;
        await repository.SaveWarningDaysAsync(command.Days, ct);
        return EmployeeSaveStatus.Saved;
    }
}
