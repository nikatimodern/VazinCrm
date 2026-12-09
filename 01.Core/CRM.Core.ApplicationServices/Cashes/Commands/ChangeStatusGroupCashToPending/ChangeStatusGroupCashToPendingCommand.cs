using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Cashes.Enums;
using CRM.Core.Domain.Cashes.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.ExternalSoftwares.Entites;
using CRM.Core.Domain.ExternalSoftwares.Enums;
using CRM.Core.Domain.Querying;
using CRM.Core.ApplicationServices.Cashes.Abstractions;
using CRM.Core.ApplicationServices.Cashes.Dtos;
using CRM.Core.ApplicationServices.Cashes.Services;

namespace CRM.Core.ApplicationServices.Cashes.Commands.ChangeStatusGroupCashToPending;
public sealed record ChangeStatusGroupCashToPendingCommand(List<Guid> ListIds) : ICommand<CashOutcome>;
public sealed class ChangeStatusGroupCashToPendingCommandHandler(ICashRepository repository, CurrentActor actor, CashWorkflow workflow, IDocumentAccess access) : ICommandHandler<ChangeStatusGroupCashToPendingCommand, CashOutcome>
{
    public async Task<CashOutcome> HandleAsync(ChangeStatusGroupCashToPendingCommand request, CancellationToken ct)
    {
        var listIds = request.ListIds;
        await repository.BeginAsync(ct);
        try
        {
            if (listIds == null || listIds.Count == 0)
                return new(400, "لیست انتخاب‌شده خالی است.");
            var current = await actor.GetAsync(ct);
            var user = current.User;
            var cashes = await repository.GetByIdsAsync(listIds, ct);
            if (cashes.Count != listIds.Distinct().Count() || cashes.Any(c => c.Status != CashStatusEnum.ثبت_موقت))
                return new(409, "تمام هزینه‌های انتخاب‌شده باید ثبت موقت باشند.");
            if (!await access.HasAsync("CashGroup", "Create", ct)) return new(403);
            var owners = new HashSet<Guid>();
            foreach (var cash in cashes)
            {
                if (!await access.CanAsync("Cash", "ChangeStatus", cash.Id, ct))
                    return new(403, "ارسال هزینه تنخواه دیگران مجاز نیست.");
                var cashier = cash.CashierId.HasValue ? await repository.GetCashierAsync(cash.CashierId.Value, false, ct) : null;
                if (cashier == null) return new(409, "تنخواه‌دار معتبر نیست.");
                owners.Add(cashier.UserId);
            }
            if (owners.Count > 1)
                return new(409, "هزینه‌های یک گروه باید متعلق به یک تنخواه‌دار باشند.");
            await workflow.AttachCashesToNewGroup(cashes, CashStatusEnum.در_دست_تایید, user, ct);
            await repository.SaveAsync(ct);
            await repository.CommitAsync(ct);
            return new(200);
        }
        catch (OperationCanceledException)when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            await repository.RollbackAsync(CancellationToken.None);
            return new(400);
        }
    }
}
