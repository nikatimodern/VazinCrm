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

namespace CRM.Core.ApplicationServices.RequestAmounts.Commands.UpdateRequestAmount;
public sealed record UpdateRequestAmountCommand(RequestAmount Model) : ICommand<RequestAmountOutcome>;
public sealed class UpdateRequestAmountCommandHandler(IRequestAmountRepository repository, CurrentActor actor, IApplicationDates dates, IApplicationAudit audit, IDocumentAccess access) : ICommandHandler<UpdateRequestAmountCommand, RequestAmountOutcome>
{
    public async Task<RequestAmountOutcome> HandleAsync(UpdateRequestAmountCommand request, CancellationToken ct)
    {
        var model = request.Model;
        if (model == null)
            return new(400);
        if (!Enum.IsDefined(model.RequestAmountType) || !model.TargetPersonId.HasValue || model.TargetPersonId.Value == Guid.Empty)
            return new(400, "مقصد درخواست وجه معتبر نیست.");
        var targetName = await repository.GetTargetPersonTextAsync(model.RequestAmountType, model.TargetPersonId.Value, ct);
        if (string.IsNullOrWhiteSpace(targetName))
            return new(400, "شخص مقصد با نقش انتخاب‌شده یافت نشد.");
        model.TargetPersonTxt = targetName;
        await repository.BeginAsync(ct);
        try
        {
            var current = await actor.GetAsync(ct);
            var user = current.User;
            model.RequestStatusTxt = model.RequestStatus.ToString().Replace("_", " ");
            model.RequestAmountTypeTxt = model.RequestAmountType.ToString().Replace("_", " ");
            model.DocTypeTxt = model.DocType.ToString().Replace("_", " ");
            model.ModifyDate = DateTime.Now;
            model.ModifyDateTxt = dates.PersianNow();
            model.UserModify = user.FullName;
            model.UserModifyID = user.Id;
            var entity = await repository.GetAsync(model.Id, true, ct);
            if (entity == null)
            {
                await repository.RollbackAsync(CancellationToken.None);
                return new(404, "رکوردی یافت نشد!");
            }

            if (entity.RequestAmountType == RequestAmountTypeEnum.تنخواه || model.RequestAmountType == RequestAmountTypeEnum.تنخواه)
            {
                if (!await access.CanAsync("RequestAmount", "Edit", entity.Id, ct))
                    return new(403, "دسترسی به درخواست وجه مجاز نیست.");
                if (entity.RequestStatus != RequestStatusEnum.ثبت_اولیه || model.RequestStatus != entity.RequestStatus)
                    return new(409, "فقط درخواست وجه ثبت اولیه قابل ویرایش است.");
                model.AcceptedAmount = entity.AcceptedAmount;
                model.AcceptedAmountPercent = entity.AcceptedAmountPercent;
            }

            // Changing the recipient after a payment was recorded would make the
            // existing destination bank account belong to the wrong person.
            if (entity.RequestAmountPayments?.Any() == true &&
                (entity.TargetPersonId != model.TargetPersonId ||
                 entity.RequestAmountType.GetTargetKind() != model.RequestAmountType.GetTargetKind()))
            {
                await repository.RollbackAsync(CancellationToken.None);
                return new(400, "پس از ثبت پرداخت، تغییر شخص مقصد یا نوع مقصد مجاز نیست.");
            }
            if (entity.RequestAmountType == RequestAmountTypeEnum.تنخواه && entity.RequestAmountPayments?.Any() == true)
            {
                var paid = await repository.GetPaidAmountAsync(entity.Id, ct);
                if (model.RequestStatus != entity.RequestStatus || model.AcceptedAmount < paid)
                    return new(409, "وضعیت و مبلغ تاییدشده باید با پرداخت‌های تنخواه مطابقت داشته باشد.");
            }
            await audit.LogAsync(entity, model, LogActionEnum.ویرایش, user, ct, ["RequestAmountOrderHeads"]);
            repository.Apply(entity, model);
            entity.RequestAmountSupplyFactor = model.RequestAmountSupplyFactor;
            entity.RequestAmountOrderHeads = model.RequestAmountOrderHeads;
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
