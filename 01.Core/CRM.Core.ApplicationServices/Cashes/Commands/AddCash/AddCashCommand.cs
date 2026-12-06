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

namespace CRM.Core.ApplicationServices.Cashes.Commands.AddCash;
public sealed record AddCashCommand(Cash Model) : ICommand<CashOutcome>;
public sealed class AddCashCommandHandler(ICashRepository repository, CurrentActor actor, IApplicationDates dates, IApplicationAudit audit, ICashEffects effects, CashWorkflow workflow) : ICommandHandler<AddCashCommand, CashOutcome>
{
    public async Task<CashOutcome> HandleAsync(AddCashCommand request, CancellationToken ct)
    {
        var model = request.Model;
        if (model == null)
            return new(400);
        if (!System.Text.RegularExpressions.Regex.IsMatch(model.CostDate ?? string.Empty,
                @"\A[0-9۰-۹٠-٩]{4}/[0-9۰-۹٠-٩]{2}/[0-9۰-۹٠-٩]{2}\z")
            || dates.ParsePersian(model.CostDate) is not DateTime paymentDate)
            return new(400, "تاریخ پرداخت معتبر نیست.");
        if (paymentDate.Date > DateTime.Today)
            return new(400, "تاریخ پرداخت نمی‌تواند بعد از امروز باشد.");

        if (model.Fee < 0)
            return new(400, "کارمزد بانکی معتبر نیست.");
        if (model.Amount <= 0)
            return new(400, "مبلغ هزینه برای معتبر نیست.");
        if (model.CashierId is not Guid cashierId)
            return new(400, "تنخواه‌دار معتبر نیست.");
        await repository.BeginAsync(ct);
        try
        {
            var current = await actor.GetAsync(ct);
            var user = current.User;
            var financial = current.HasRole("مدیر ارشد", "مدیر مالی", "کارشناس مالی");
            var cashier = await repository.GetCashierAsync(cashierId, false, ct);
            if (cashier == null)
                return new(404, "تنخواه‌دار یافت نشد.");
            if (!financial && cashier.UserId != Guid.Parse(user.Id))
                return new(403, "دسترسی به این تنخواه مجاز نیست.");

            Cash? oldCash = null;
            if (model.Id != Guid.Empty)
            {
                oldCash = await repository.GetAsync(model.Id, true, ct);
                if (oldCash == null) return new(404, "رکوردی یافت نشد!");
                var oldCashier = oldCash.CashierId.HasValue ? await repository.GetCashierAsync(oldCash.CashierId.Value, false, ct) : null;
                if (!financial && oldCashier?.UserId != Guid.Parse(user.Id))
                    return new(403, "دسترسی به این تنخواه مجاز نیست.");
                if (oldCash.Status != CashStatusEnum.ثبت_موقت || oldCash.PaymentVoucherNumber.HasValue || await repository.IsMappedAsync(oldCash.Id, ct))
                    return new(409, "فقط هزینه ثبت موقت و ارسال‌نشده قابل ویرایش است.");
            }

            var balance = await repository.GetBalanceAsync(cashierId, ct);
            var existingDebit = oldCash == null ? null : await repository.GetDebitAsync(oldCash.Id, ct);
            var previous = existingDebit?.CashierId == cashierId ? existingDebit.debit ?? 0m : 0m;
            if (balance?.PreventOverdraft == true && model.TotalAmount > previous && model.TotalAmount - previous > balance.Balance)
                return new(400, "مبلغ هزینه بیشتر از مانده تنخواه است.");

            // Status and owner are determined on the server, never from the browser.
            model.Status = CashStatusEnum.ثبت_موقت;
            model.CashGroupId = oldCash?.CashGroupId;
            model.PaymentVoucherNumber = oldCash?.PaymentVoucherNumber;
            model.IsDeleted = false;
            model.Accountancy = null;
            model.CashExternalSoftwares = cashier.CashierExternalSoftwares.Select(x => new CashExternalSoftware { ExternalSoftwareId = x.ExternalSoftwareId, TafsiliCode = x.TafsiliCode }).ToList();
            model.CostDateMiladi = paymentDate.Date;
            model.StatusTxt = model.Status.ToString().Replace("_", " ");
            if (model.Id == Guid.Empty)
            {
                model.UserCreator = user.FullName;
                model.UserCreatorID = user.Id;
                repository.Add(model);
                await repository.SaveAsync(ct);
                await audit.LogAsync(model, null, LogActionEnum.ثبت, user, ct);
            }
            else
            {
                model.UserCreatorID = oldCash!.UserCreatorID;
                model.UserCreator = oldCash.UserCreator;
                model.CreateDate = oldCash.CreateDate;
                model.CreateDateTxt = oldCash.CreateDateTxt;
                model.Serial = oldCash.Serial;
                model.ModifyDate = DateTime.Now;
                model.ModifyDateTxt = dates.PersianNow();
                model.UserModify = user.FullName;
                model.UserModifyID = user.Id;
                await audit.LogAsync(oldCash, model, LogActionEnum.ویرایش, user, ct, ["CashOrderHeads"]);
                repository.Apply(oldCash, model);
                oldCash.CashOrderHeads = model.CashOrderHeads;
            }

            var attach = effects.SaveAttachments(model.Attachments ?? []);
            foreach (var att in attach ?? [])
            {
                att.EntityId = model.Id;
            }

            repository.SaveAttachments(attach ?? []);
            await workflow.SyncCashAccountancyDebit(model, user, ct);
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
