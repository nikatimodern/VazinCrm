using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.ApplicationServices.HumanResources.Services;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrOrganizationItem;

public sealed record SaveHrOrganizationItemCommand(HrOrganizationChange Change) : ICommand<EmployeeSaveStatus>;

public sealed class SaveHrOrganizationItemCommandHandler(IHrEmployeeAccess access, IHrOrganizationRepository repository)
    : ICommandHandler<SaveHrOrganizationItemCommand, EmployeeSaveStatus>
{
    public async Task<EmployeeSaveStatus> HandleAsync(SaveHrOrganizationItemCommand command, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        if (!rights.CanView || !rights.CanCreate || string.IsNullOrWhiteSpace(rights.ActorId))
            return EmployeeSaveStatus.Denied;
        var change = command.Change;
        if (!Enum.IsDefined(change.Kind) || string.IsNullOrWhiteSpace(change.Name) || change.Name.Trim().Length > 150 ||
            change.Id == Guid.Empty || change.RelatedId == Guid.Empty ||
            (change.Id.HasValue ? change.Version?.Length != 8 :
                string.IsNullOrWhiteSpace(change.Code) || change.Code.Trim().Length > 40))
            return EmployeeSaveStatus.Invalid;
        return await repository.SaveAsync(change, rights.ActorId, HrBusinessDate.Today(), ct);
    }
}
