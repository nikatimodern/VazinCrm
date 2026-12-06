using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Commands.SetHrAccountStatus;

public sealed record SetHrAccountStatusCommand(Guid EmployeeId, bool Enabled) : ICommand<EmployeeSaveStatus>;

public sealed class SetHrAccountStatusCommandHandler(IHrEmployeeAccess access, IEmployeeProfileRepository profiles,
    IAccountUserRepository users) : ICommandHandler<SetHrAccountStatusCommand, EmployeeSaveStatus>
{
    public async Task<EmployeeSaveStatus> HandleAsync(SetHrAccountStatusCommand command, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        if (!rights.CanView || string.IsNullOrWhiteSpace(rights.ActorId) ||
            !rights.ViewEmployeeIds.Contains(command.EmployeeId) || !rights.EditEmployeeIds.Contains(command.EmployeeId))
            return EmployeeSaveStatus.Denied;

        var accountId = await profiles.GetLinkedAccountIdAsync(command.EmployeeId, rights.EditEmployeeIds, ct);
        if (string.IsNullOrWhiteSpace(accountId)) return EmployeeSaveStatus.NotFound;
        if (accountId == rights.ActorId || !rights.ImportAccountIds.Contains(accountId))
            return EmployeeSaveStatus.Denied;
        var user = await users.FindByIdAsync(accountId, ct);
        if (user == null || !user.IsEmployee) return EmployeeSaveStatus.NotFound;
        var active = !user.LockoutEnd.HasValue || user.LockoutEnd.Value <= DateTimeOffset.UtcNow;
        if (active == command.Enabled) return EmployeeSaveStatus.Saved;

        user.LockoutEnd = command.Enabled ? null : DateTimeOffset.UtcNow.AddYears(300);
        var result = await users.UpdateLockoutAsync(user, ct);
        return result.Succeeded ? EmployeeSaveStatus.Saved : EmployeeSaveStatus.Conflict;
    }
}
