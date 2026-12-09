using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.ApplicationServices.Abstractions.Identity;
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

namespace CRM.Core.ApplicationServices.Cashes.Services;
public sealed class CashWorkflow(ICashRepository repository, IApplicationDates dates)
{
    public async Task ChangeCashStatus(CashStatusEnum status, Cash data, AppUser user, CancellationToken ct)
    {
        data.Status = status;
        data.StatusTxt = status.ToString().Replace("_", " ");
        data.ModifyDate = DateTime.Now;
        data.ModifyDateTxt = dates.PersianNow();
        data.UserModify = user.FullName;
        data.UserModifyID = user.Id;
        await SyncCashAccountancyDebit(data, user, ct);
    }

    public async Task AttachCashesToNewGroup(List<Cash> cashList, CashStatusEnum status, AppUser user, CancellationToken ct)
    {
        if (cashList == null || cashList.Count == 0)
            return;
        var group = new CashGroup
        {
            UserCreator = user.FullName,
            UserCreatorID = user.Id
        };
        repository.AddGroup(group);
        foreach (var cash in cashList)
        {
            await ChangeCashStatus(status, cash, user, ct);
            cash.CashGroup = group;
        }
    }

    public async Task SyncCashAccountancyDebit(Cash cash, AppUser user, CancellationToken ct)
    {
        if (cash.CashierId is not Guid cashierId)
            throw new InvalidOperationException("تنخواه‌دار معتبر نیست.");

        var acc = await repository.GetDebitAsync(cash.Id, ct);
        if (acc == null)
        {
            acc = new Accountancy
            {
                CashId = cash.Id,
                UserCreatorID = user.Id,
                UserCreator = user.FullName,
            };
            repository.AddDebit(acc);
        }
        else
        {
            acc.UserModifyID = user.Id;
            acc.UserModify = user.FullName;
            acc.ModifyDate = DateTime.Now;
            acc.ModifyDateTxt = dates.PersianNow();
        }

        acc.CashierId = cashierId;
        acc.InvoiceType = InvoiceTypeEnum.تنخواه;
        acc.InvoiceTypeTxt = nameof(InvoiceTypeEnum.تنخواه);
        acc.AccType = AcEnum.بدهکاری;
        acc.AccTypeTxt = nameof(AcEnum.بدهکاری);
        acc.PayType = PayTypeEnum.نقدی;
        acc.PayTypeTxt = nameof(PayTypeEnum.نقدی);
        acc.debit = cash.TotalAmount;
        acc.credit = null;
        acc.date = cash.CostDateMiladi;
        acc.dateSh = cash.CostDate;
        acc.Status = cash.Status switch
        {
            CashStatusEnum.ثبت_موقت => AccStatusEnum.ثبت_اولیه,
            CashStatusEnum.در_دست_تایید => AccStatusEnum.در_دست_تایید,
            CashStatusEnum.تایید_شده => AccStatusEnum.تایید_شده,
            _ => throw new InvalidOperationException("وضعیت تنخواه معتبر نیست.")
        };
        acc.Accepted = cash.Status == CashStatusEnum.تایید_شده;
        acc.AcceptedUser = acc.Accepted == true ? user.FullName : null;
        acc.AcceptedUserId = acc.Accepted == true ? user.Id : null;
    }
}
