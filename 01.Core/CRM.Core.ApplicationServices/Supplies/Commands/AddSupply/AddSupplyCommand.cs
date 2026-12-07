using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Supplies.Dtos;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Core.Domain.Supplies.Models;
using CRM.Core.Domain.Supplies.Repositories;

namespace CRM.Core.ApplicationServices.Supplies.Commands.AddSupply;
public sealed record AddSupplyCommand(List<Supply> Model) : ICommand<SupplyResult>;
public sealed class AddSupplyCommandHandler(ISupplyWriteRepository repository, ISupplyIntegrationServices integrations, CurrentActor actor) : ICommandHandler<AddSupplyCommand, SupplyResult>
{
    public async Task<SupplyResult> HandleAsync(AddSupplyCommand command, CancellationToken cancellationToken)
    {
        var model = command.Model;
        var current = await actor.FindAsync(cancellationToken);
        if (current == null)
            return SupplyResult.Unauthenticated();
        var user = current.User;
        if (model == null || model.Count == 0)
            return SupplyResult.Invalid();
        try
        {
            foreach (var item in model)
            {
                if (item.Id == Guid.Empty)
                {
                    item.UserCreator = user.FullName;
                    item.UserCreatorID = user.Id;
                    repository.AddSupply(item);
                    await integrations.LogChangeAsync(item, null, LogActionEnum.ثبت, user, cancellationToken);
                }
                else
                {
                    item.UserModify = user.FullName;
                    item.UserModifyID = user.Id;
                    item.ModifyDate = DateTime.Now;
                    item.ModifyDateTxt = integrations.GetDateTimePersian();
                    var oldSupply = await repository.GetSupplyForAuditAsync(item.Id, cancellationToken);
                    await integrations.LogChangeAsync(oldSupply, item, LogActionEnum.ویرایش, user, cancellationToken);
                    repository.UpdateSupply(item);
                }
            }

            await repository.SaveChangesAsync(cancellationToken);
            return SupplyResult.Success(true);
        }
        catch (Exception)when (!cancellationToken.IsCancellationRequested)
        {
            return SupplyResult.Invalid();
        }
    }
}
