using System.Threading;
using CRM.Core.Domain.AccessCatalog.Repositories;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Accountancies.Abstractions;
using CRM.Core.ApplicationServices.Accountancies.Dtos;
using CRM.Core.Domain;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.EndPoint.FrontEnd.Models.Accountancy;
using CRM.EndPoint.FrontEnd.Models.PushNotification;
using CRM.EndPoint.FrontEnd.IServices.PushNotification;
using CRM.EndPoint.FrontEnd.IServices.ViewRender;
using CRM.EndPoint.FrontEnd.Services.Carizo;
using CRM.EndPoint.FrontEnd.Services.SignalR;
using Microsoft.AspNetCore.SignalR;

namespace CRM.EndPoint.FrontEnd.Services.Accountancies;
public sealed class AccountancyEffects(Service service, TaskServices tasks, IHubContext<TaskHub> hub, IPushQueue push, IViewRenderService views, IDocumentAccess access) : IAccountancyEffects
{
    public int ParseNumber(string value) => TextService.convertToInt(value ?? "");
    public Task<string> RenderPaymentsAsync(PaymentPartialData x, CancellationToken ct) => views.RenderToStringAsync("GetAllPaymentPartial", new PaymentPartialVModel { Items = x.Items, UserId = x.UserId, IsCreatorParent = x.IsCreatorParent, IsCustomer = x.IsCustomer, CanApprovePreFactor = x.CanApprovePreFactor, CanSubmitAll = x.CanSubmitAll, Type = x.Type, PassType = x.PassType });
    public async Task RejectNotificationAsync(Accountancy acc, AppUser user, CancellationToken ct)
    {
        var sources = new System.Collections.Generic.List<RecordAccessTarget> { new("Accountancy", acc.Id) };
        if (acc.pfid is System.Guid preFactorId) sources.Add(new("PreFactor", preFactorId));
        if (acc.CustomerId is System.Guid customerId) sources.Add(new("Customer", customerId));
        if ((await access.AllowedRecipientsAsync([acc.UserCreatorID], sources, ct)).Count == 0) return;
        var message = $"<p>{acc.AccTypeTxt} شماره {acc.SerialNum} مربوط به پیش‌فاکتور {acc.pfSerialNumber} (مشتری {acc.CustomerName}) با توضیحات زیر نیاز به اصلاح دارد:</p>";
        message += $"توضیحات: <u>'{acc.CommentText?.Trim().Replace("\n", " ")}'</u>";
        if ((await access.AllowedRecipientsAsync([acc.UserCreatorID], [new("Email")], ct)).Count != 0)
            await service.AddEmail($"{acc.AccTypeTxt} نیاز به اصلاح", message, user, acc.UserCreatorID, acc.UserCreator, EntityTypeEnum.Accountancy, acc.Id);
        push.Enqueue(new PushQueueItem { UserId = acc.UserCreatorID, Sources = sources.ToArray(), Title = "واریزی نیاز به اصلاح", Body = $"{acc.AccTypeTxt} مربوط به پیش‌فاکتور {acc.pfSerialNumber} نیاز به اصلاح دارد.", Url = "/Email/Index", Tag = "acc" + acc.SerialNum });
    }

    public async Task SetTasksAsync(Accountancy acc, bool approved, CancellationToken ct)
    {
        if (approved)
            await tasks.CreatePreFactorAccountancyTasks(acc, ct);
        else
            await tasks.RemoveAccountancyTasks(acc.Id);
    }

    public Task RefreshTasksAsync(CancellationToken ct) => hub.Clients.All.SendAsync("RefreshTasks", ct);
    public Task NotifyPendingAsync(CancellationToken ct) => hub.Clients.Groups("کارشناس مالی", "مدیر تامین", "کارشناس تامین", "مدیر ارشد").SendAsync("countOfPendingCartable", ct);
}
