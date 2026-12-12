using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Accountancies.Commands.ChangeStatusAllAcc;
using CRM.Core.ApplicationServices.Accountancies.Dtos;

namespace CRM.Core.ApplicationServices.Accountancies.Commands.ChangeStatusAcc;

public sealed record ChangeStatusAccCommand(Guid Id) : ICommand<AccountancyOutcome>;

public sealed class ChangeStatusAccCommandHandler(
    ICommandHandler<ChangeStatusAllAccCommand, AccountancyOutcome> submit)
    : ICommandHandler<ChangeStatusAccCommand, AccountancyOutcome>
{
    public Task<AccountancyOutcome> HandleAsync(ChangeStatusAccCommand request, CancellationToken ct) =>
        submit.HandleAsync(new ChangeStatusAllAccCommand([request.Id]), ct);
}
