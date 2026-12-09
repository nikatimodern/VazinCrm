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

namespace CRM.Core.ApplicationServices.Cashes.Commands.ChangeStatusCash;
public sealed record ChangeStatusCashCommand(Guid Id, CashStatusEnum Status) : ICommand<CashOutcome>;
public sealed class ChangeStatusCashCommandHandler(ICashRepository repository, CurrentActor actor, CashWorkflow workflow, IDocumentAccess access) : ICommandHandler<ChangeStatusCashCommand, CashOutcome>
{
    public async Task<CashOutcome> HandleAsync(ChangeStatusCashCommand request, CancellationToken ct)
    {
        var id = request.Id;
        var status = request.Status;
        try
        {
            await repository.BeginAsync(ct);
            var current = await actor.GetAsync(ct);
            var user = current.User;
            var data = await repository.GetAsync(id, true, ct);
            if (data == null)
                return new(404, "تنخواه یافت نشد.");
            if (!Enum.IsDefined(status) || !await access.CanAsync("Cash", "ChangeStatus", id, ct))
                return new(403, "تغییر وضعیت مجاز نیست.");
            if (data.Status == status) return new(200);
            if (!(data.Status == CashStatusEnum.ثبت_موقت && status == CashStatusEnum.در_دست_تایید) && !await access.CanAsync("Cash", "Approve", id, ct))
                return new(403, "تغییر وضعیت مجاز نیست.");
            if (await repository.IsMappedAsync(data.Id, ct) || data.PaymentVoucherNumber.HasValue)
                return new(409, "ابتدا ارتباط مالی یا خروجی ثبت‌شده تنخواه را تعیین تکلیف کنید.");
            if (!((data.Status == CashStatusEnum.ثبت_موقت && status == CashStatusEnum.در_دست_تایید)
                || (data.Status == CashStatusEnum.در_دست_تایید && (status == CashStatusEnum.ثبت_موقت || status == CashStatusEnum.تایید_شده))
                || (data.Status == CashStatusEnum.تایید_شده && status == CashStatusEnum.در_دست_تایید)))
                return new(409, "تغییر وضعیت تنخواه معتبر نیست.");
            if (data.CashGroupId == null && data.Status == CashStatusEnum.ثبت_موقت && status == CashStatusEnum.در_دست_تایید)
            {
                await workflow.AttachCashesToNewGroup([data], status, user, ct);
            }
            else
            {
                await workflow.ChangeCashStatus(status, data, user, ct);
                if (status == CashStatusEnum.ثبت_موقت) data.CashGroupId = null;
            }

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
