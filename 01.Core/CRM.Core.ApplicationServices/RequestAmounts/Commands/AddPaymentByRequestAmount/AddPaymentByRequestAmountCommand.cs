using CRM.Core.Domain.Accountancies.Repositories;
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

namespace CRM.Core.ApplicationServices.RequestAmounts.Commands.AddPaymentByRequestAmount;
public sealed record AddPaymentByRequestAmountCommand(Payment Model) : ICommand<RequestAmountOutcome>;
public sealed class AddPaymentByRequestAmountCommandHandler(IRequestAmountRepository repository, CurrentActor actor, RequestAmountWorkflow workflow, IAccountancyRepository bankAccounts) : ICommandHandler<AddPaymentByRequestAmountCommand, RequestAmountOutcome>
{
    public async Task<RequestAmountOutcome> HandleAsync(AddPaymentByRequestAmountCommand request, CancellationToken ct)
    {
        var model = request.Model;
        if (model == null)
            return new(400);
        await repository.BeginAsync(ct);
        try
        {
            var user = (await actor.GetAsync(ct)).User;
            Payment? oldPayment = null;
            if (model.Id != Guid.Empty)
            {
                oldPayment = await repository.GetPaymentAsync(model.Id, false, ct);
                if (oldPayment == null) return new(404, "پرداخت یافت نشد.");
                var oldIds = (oldPayment.RequestAmountPayments ?? []).Select(x => x.RequestAmountId).ToHashSet();
                var newIds = (model.RequestAmountPayments ?? []).Select(x => x.RequestAmountId).ToHashSet();
                if (!oldIds.SetEquals(newIds))
                    return new(409, "برای تغییر درخواست‌های مرتبط، ابتدا پرداخت قبلی را حذف کنید.");
            }
            if (oldPayment == null || oldPayment.FromAccountId != model.FromAccountId)
            {
                var bank = await bankAccounts.GetBankAsync(model.FromAccountId, false, ct);
                if (bank == null || !bank.Active || bank.BankAccountType != BankAccountTypeEnum.شرکت)
                {
                    await repository.RollbackAsync(CancellationToken.None);
                    return new(400, "حساب مبدأ فعال یا معتبر نیست.");
                }
            }
            if (oldPayment == null || oldPayment.ToAccountId != model.ToAccountId)
            {
                var bank = await bankAccounts.GetBankAsync(model.ToAccountId, false, ct);
                if (bank == null || !bank.Active)
                {
                    await repository.RollbackAsync(CancellationToken.None);
                    return new(400, "حساب مقصد فعال یا معتبر نیست.");
                }
            }
            var validation = await workflow.ValidateRequestAmountsPayment(model, ct);
            if (!validation.IsValid)
            {
                await repository.RollbackAsync(CancellationToken.None);
                return new(400, validation.Message);
            }
            var isNewPayment = model.Id == Guid.Empty;
            if (!await workflow.AddOrUpdatePayment(model, user, isNewPayment, ct))
            {
                await repository.RollbackAsync(CancellationToken.None);
                return new(403);
            }
            await workflow.SyncRequestAmountsPaymentState(model, user, isNewPayment, ct);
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
