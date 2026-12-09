using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.RequestAmounts.Enums;
using CRM.Core.Domain.RequestAmounts.Repositories;
using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.Payments.Enums;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.ApplicationServices.RequestAmounts.Abstractions;
using CRM.Core.ApplicationServices.RequestAmounts.Services;
using CRM.Core.ApplicationServices.RequestAmounts.Dtos;

namespace CRM.Core.ApplicationServices.RequestAmounts.Commands.SetAcceptedRequestAmount;
public sealed record SetAcceptedRequestAmountCommand(RequestAmount Model) : ICommand<RequestAmountOutcome>;
public sealed class SetAcceptedRequestAmountCommandHandler(IRequestAmountRepository repository, CurrentActor actor, IApplicationDates dates, IApplicationAudit audit, IRequestAmountEffects effects, IDocumentAccess access) : ICommandHandler<SetAcceptedRequestAmountCommand, RequestAmountOutcome>
{
    public async Task<RequestAmountOutcome> HandleAsync(SetAcceptedRequestAmountCommand request, CancellationToken ct)
    {
        var model = request.Model;
        if (model == null)
            return new(400);
        try
        {
            await repository.BeginAsync(ct);
            var current = await actor.GetAsync(ct);
            var user = current.User;
            var oldItem = await repository.GetAsync(model.Id, false, ct);
            var item = await repository.GetAsync(model.Id, true, ct);
            if (item == null)
                return new(404, "رکوردی یافت نشد!");
            if (item.RequestAmountType == RequestAmountTypeEnum.تنخواه)
            {
                if (!await access.CanAsync("RequestAmount", "Approve", item.Id, ct))
                    return new(403, "تایید درخواست وجه مجاز نیست.");
                if (item.RequestStatus != RequestStatusEnum.در_انتظار_تایید_مدیرعامل || model.AcceptedAmount <= 0 || model.AcceptedAmount > item.Amount || await repository.GetPaidAmountAsync(item.Id, ct) > 0)
                    return new(409, "وضعیت یا مبلغ تاییدشده درخواست وجه معتبر نیست.");
            }
            item.AcceptedAmount = model.AcceptedAmount;
            item.RequestStatus = RequestStatusEnum.در_انتظار_ارسال_به_مالی;
            item.RequestStatusTxt = nameof(RequestStatusEnum.در_انتظار_ارسال_به_مالی).Replace("_", " ");
            item.UserModify = user.FullName;
            item.UserModifyID = user.Id;
            item.ModifyDate = DateTime.Now;
            item.ModifyDateTxt = dates.PersianNow();
            item.AcceptedAmountPercent = model.AcceptedAmountPercent;
            await audit.LogAsync(oldItem, item, LogActionEnum.تایید_و_تغییر_وضعیت, user, ct);
            await repository.SaveAsync(ct);
            await repository.CommitAsync(ct);
            await effects.NotifyAsync(ct);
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
