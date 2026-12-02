using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Administration.Dtos;
using CRM.Core.ApplicationServices.Security;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AppUsers.Repositories;

namespace CRM.Core.ApplicationServices.Administration.Commands.ResetAdminUserPassword;

public sealed record ResetAdminUserPasswordCommand(string UserId, string Password) : ICommand<AdminMutationResult>;

public sealed class ResetAdminUserPasswordCommandHandler(IAdminUserRepository users, IDocumentReadAccess access)
    : ICommandHandler<ResetAdminUserPasswordCommand, AdminMutationResult>
{
    public async Task<AdminMutationResult> HandleAsync(ResetAdminUserPasswordCommand request, CancellationToken ct)
    {
        await AdministrationAccess.DemandAsync(access, "ViewUsers", ct);
        await AdministrationAccess.DemandAsync(access, "ResetUserPassword", ct);
        if (string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.Password) || request.Password.Length > 128)
            return new(400, "شناسه کاربر و رمز جدید را وارد کنید.");
        var result = await users.ResetPasswordAsync(request.UserId, request.Password, ct);
        return result.Succeeded ? new(200) : AdminMutationResult.Failure(result);
    }
}
