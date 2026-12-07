using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Commands.ManageHrAccount;

public sealed record ManageHrAccountCommand(HrAccountChange Change) : ICommand<HrAccountChangeResult>;

public sealed class ManageHrAccountCommandHandler(IHrEmployeeAccess access, IEmployeeProfileRepository profiles)
    : ICommandHandler<ManageHrAccountCommand, HrAccountChangeResult>
{
    public async Task<HrAccountChangeResult> HandleAsync(ManageHrAccountCommand command, CancellationToken ct)
    {
        var change = command.Change;
        var rights = await access.GetAsync(ct);
        if (change == null || !Enum.IsDefined(change.Operation) || change.EmployeeId == Guid.Empty || change.RowVersion?.Length != 8)
            return new(EmployeeSaveStatus.Invalid);
        if (!rights.CanView || !rights.CanCreate || string.IsNullOrWhiteSpace(rights.ActorId) ||
            !rights.ViewEmployeeIds.Contains(change.EmployeeId) || !rights.EditEmployeeIds.Contains(change.EmployeeId))
            return new(EmployeeSaveStatus.Denied);
        if (change.Operation == HrAccountOperation.Create &&
            (string.IsNullOrWhiteSpace(change.UserName) || change.UserName.Trim().Length > 256 ||
             string.IsNullOrWhiteSpace(change.PhoneNumber) || change.PhoneNumber.Trim().Length > 24 ||
             string.IsNullOrWhiteSpace(change.Email) || change.Email.Trim().Length > 254 ||
             !System.Net.Mail.MailAddress.TryCreate(change.Email.Trim(), out _) ||
             string.IsNullOrWhiteSpace(change.Password) || change.Password.Length > 256))
            return new(EmployeeSaveStatus.Invalid, "نام کاربری، شماره همراه، ایمیل و رمز عبور معتبر الزامی هستند.");
        return await profiles.ChangeAccountAsync(change, rights.ActorId, rights.EditEmployeeIds, rights.ImportAccountIds, ct);
    }
}
