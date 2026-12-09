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

namespace CRM.Core.ApplicationServices.RequestAmounts.Commands.ChangeStatusRequestAmount;
public sealed record ChangeStatusRequestAmountCommand(Guid Id, RequestStatusEnum Status) : ICommand<RequestAmountOutcome>;
public sealed class ChangeStatusRequestAmountCommandHandler(IRequestAmountRepository repository, CurrentActor actor, IRequestAmountEffects effects, RequestAmountWorkflow workflow, IDocumentAccess access) : ICommandHandler<ChangeStatusRequestAmountCommand, RequestAmountOutcome>
{
    public async Task<RequestAmountOutcome> HandleAsync(ChangeStatusRequestAmountCommand request, CancellationToken ct)
    {
        var id = request.Id;
        var status = request.Status;
        if (id == Guid.Empty)
            return new(400);
        try
        {
            await repository.BeginAsync(ct);
            var current = await actor.GetAsync(ct);
            var user = current.User;
            var item = await repository.GetAsync(id, true, ct);
            if (item == null)
                return new(404, "رکوردی یافت نشد!");
            if (item.RequestAmountType == RequestAmountTypeEnum.تنخواه)
            {
                var canChange = await access.CanAsync("RequestAmount", "ChangeStatus", id, ct);
                var director = await access.CanAsync("RequestAmount", "Approve", id, ct);
                var financial = await access.CanAsync("RequestAmount", "Pay", id, ct);
                var allowed = item.RequestStatus switch
                {
                    RequestStatusEnum.ثبت_اولیه => canChange && status == RequestStatusEnum.در_انتظار_تایید_مدیرعامل,
                    RequestStatusEnum.در_انتظار_تایید_مدیرعامل => (canChange && director) && status == RequestStatusEnum.ثبت_اولیه,
                    RequestStatusEnum.در_انتظار_ارسال_به_مالی => (canChange && director) && (status == RequestStatusEnum.در_انتظار_پرداخت || status == RequestStatusEnum.در_انتظار_تایید_مدیرعامل || status == RequestStatusEnum.پرداخت_شده),
                    RequestStatusEnum.در_انتظار_پرداخت => (canChange && financial) && status == RequestStatusEnum.در_انتظار_تایید_مدیرعامل,
                    RequestStatusEnum.پرداخت_شده => (canChange && financial) && status == RequestStatusEnum.در_انتظار_تایید_مدیرعامل,
                    _ => false
                };
                if (status != item.RequestStatus && !allowed)
                    return new(403, "تغییر وضعیت درخواست وجه مجاز نیست.");
                if (status == RequestStatusEnum.در_انتظار_پرداخت && item.AcceptedAmount <= 0)
                    return new(409, "مبلغ تاییدشده معتبر نیست.");
                var paid = await repository.GetPaidAmountAsync(id, ct);
                if ((paid > 0) != (status == RequestStatusEnum.پرداخت_شده))
                    return new(409, "وضعیت درخواست وجه باید با پرداخت‌های ثبت‌شده مطابقت داشته باشد.");
            }
            await workflow.ChangeRequestAmountStatus(item, status, user, ct);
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
