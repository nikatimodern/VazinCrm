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

namespace CRM.Core.ApplicationServices.Cashes.Commands.DeleteCashier;
public sealed record DeleteCashierCommand(Guid Id) : ICommand<CashOutcome>;
public sealed class DeleteCashierCommandHandler(ICashRepository repository, CurrentActor actor, IApplicationDates dates, IApplicationAudit audit, ICashEffects effects) : ICommandHandler<DeleteCashierCommand, CashOutcome>
{
    public async Task<CashOutcome> HandleAsync(DeleteCashierCommand request, CancellationToken ct)
    {
        var id = request.Id;
        try
        {
            await repository.BeginAsync(ct);
            var user = (await actor.GetAsync(ct)).User;
            var item = await repository.GetCashierAsync(id, true, ct);
            if (item == null)
                return new(404, "رکوردی یافت نشد!");
            if (await repository.HasCashierActiveTransactionsAsync(item.Id, ct))
                return new(409, "ابتدا هزینه‌ها و پرداخت‌های ثبت‌شده این تنخواه را تعیین تکلیف کنید.");
            if (await repository.HasCashierActiveRequestsAsync(item.Id, ct))
                return new(409, "ابتدا درخواست‌های وجه مرتبط با این تنخواه را حذف کنید.");
            item.IsDeleted = true;
            item.ModifyDate = DateTime.Now;
            item.ModifyDateTxt = dates.PersianNow();
            item.UserModify = user.FullName;
            item.UserModifyID = user.Id;
            var otherAccounts = await repository.GetOwnCashiersAsync(item.UserId.ToString(), ct);
            if (!otherAccounts.Any(c => c.Value != item.Id))
                await effects.SetCashierRoleAsync(item.UserId, false, ct);
            repository.RemoveCashierMappings(item);
            await audit.LogAsync(item, null, LogActionEnum.حذف, user, ct);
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
