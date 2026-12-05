#nullable enable
using TaskEntity = CRM.Core.Domain.Carizos.Entities.Carizo;
using System.Linq;
using CRM.Core.Domain.Carizos.Repositories;
using CRM.Core.Domain.AccessCatalog.Repositories;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Carizos.Abstractions;
using CRM.Core.Domain.Carizos.Entities;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.EndPoint.FrontEnd.Models.Carizo;
using CRM.EndPoint.FrontEnd.Models.PushNotification;
using CRM.EndPoint.FrontEnd.IServices.PushNotification;
using CRM.EndPoint.FrontEnd.IServices.ViewRender;
using CRM.EndPoint.FrontEnd.Services.SignalR;
using Microsoft.AspNetCore.SignalR;

namespace CRM.EndPoint.FrontEnd.Services.Carizos;
public sealed class CarizoEffects(IHubContext<TaskHub> hub, IPushQueue push, IViewRenderService views, IDocumentAccess access, ICarizoRepository repository) : ICarizoEffects
{
    public Task RefreshAsync(CancellationToken ct, Guid? taskId = null) =>
        hub.Clients.All.SendAsync("TaskChanged", ct);
    public async Task<string> RenderCardsAsync(List<TaskEntity> tasks, AppUser user, int type, int location, CancellationToken ct, IReadOnlyDictionary<Guid, CarizoCapabilities>? capabilities = null) =>
        await views.RenderToStringAsync("~/Views/Carizo/GetAllTask.cshtml",
            new CarizoViewModel { CurrentUser = user, Data = tasks, _Type = type, loc = location },
            capabilities == null ? await CardCapabilitiesAsync(tasks, user.Id, ct) : new Dictionary<string, object> { ["CarizoCapabilities"] = capabilities });

    private async Task<Dictionary<string, object>> CardCapabilitiesAsync(List<TaskEntity> tasks, string userId, CancellationToken ct) =>
        new() { ["CarizoCapabilities"] = await repository.GetCapabilitiesAsync(tasks, userId, ct) };

    public async Task NotifyAssignmentsAsync(IReadOnlyCollection<TaskEntity> tasks, CancellationToken ct)
    {
        if (tasks.Count == 0) return;
        var allowed = await access.AllowedRecipientRecordsAsync("Carizo", tasks.Select(task => (task.AssignUserId, task.Id)), ct);
        foreach (var (userId, id) in allowed)
        {
            await hub.Clients.User(userId).SendAsync("NotifTask", "فعالیت کاریز شما تغییر کرد.", ct);
            push.Enqueue(new PushQueueItem
            {
                UserId = userId,
                Title = "کاریز",
                Body = "فعالیت شما تغییر کرد.",
                Tag = "carizo",
                Url = "/Carizo/Index",
                Sources = [new("Carizo", id)]
            });
        }
    }

    public async Task<object> RenderAsync(List<CRM.Core.Domain.Carizos.Entities.Carizo> tasks, AppUser user, int type, int location, bool reminders, CancellationToken ct) => new
    {
        count = tasks.Count,
        html = reminders ? await views.RenderToStringAsync("GetRemind", tasks, await CardCapabilitiesAsync(tasks, user.Id, ct)) : await RenderCardsAsync(tasks, user, type, location, ct)
    };
}
