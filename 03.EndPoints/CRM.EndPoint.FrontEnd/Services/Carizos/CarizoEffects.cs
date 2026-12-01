#nullable enable
using TaskEntity = CRM.Core.Domain.Carizos.Entities.Carizo;
using System.Linq;
using CRM.Core.Domain.Carizos.Repositories;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AccessCatalog.Entities;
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
public sealed class CarizoEffects(IHubContext<TaskHub> hub, IPushQueue push, IViewRenderService views, IAccessScopeService scopes, ICarizoRepository repository) : ICarizoEffects
{
    public Task RefreshAsync(CancellationToken ct, Guid? taskId = null) =>
        taskId.HasValue && taskId.Value != Guid.Empty
            ? hub.Clients.All.SendAsync("TaskChanged", taskId.Value, ct)
            : hub.Clients.All.SendAsync("RefreshTasks", ct);
    public async Task<string> RenderCardsAsync(List<TaskEntity> tasks, AppUser user, int type, int location, CancellationToken ct, IReadOnlyDictionary<Guid, CarizoCapabilities>? capabilities = null) =>
        await views.RenderToStringAsync("~/Views/Carizo/GetAllTask.cshtml",
            new CarizoViewModel { CurrentUser = user, Data = tasks, _Type = type, loc = location },
            capabilities == null ? await CardCapabilitiesAsync(tasks, user.Id, ct) : new Dictionary<string, object> { ["CarizoCapabilities"] = capabilities });

    private async Task<Dictionary<string, object>> CardCapabilitiesAsync(List<TaskEntity> tasks, string userId, CancellationToken ct) =>
        new() { ["CarizoCapabilities"] = await repository.GetCapabilitiesAsync(tasks, userId, ct) };

    public async Task NotifyAsync(string userId, string message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId)) return;
        if (await scopes.GetEffectiveScopeAsync(userId, "Carizo.View", ct) is not (AccessScopes.Own or AccessScopes.All or AccessScopes.SelectedUsers or AccessScopes.AllExceptSelectedUsers)) return;
        // A generic notification avoids exposing task text before row-level access is rechecked.
        await hub.Clients.User(userId).SendAsync("NotifTask",
            "فعالیت کاریز شما تغییر کرد.", ct);
    }
    public void Push(string userId, string title, string body, string tag)
    {
        push.Enqueue(new PushQueueItem { UserId = userId, Title = "کاریز",
            Body = "فعالیت شما تغییر کرد.", Tag = "carizo", Url = "/Carizo/Index" });
    }
    public async Task<object> RenderAsync(List<CRM.Core.Domain.Carizos.Entities.Carizo> tasks, AppUser user, int type, int location, bool reminders, CancellationToken ct) => new
    {
        count = tasks.Count,
        html = reminders ? await views.RenderToStringAsync("GetRemind", tasks, await CardCapabilitiesAsync(tasks, user.Id, ct)) : await RenderCardsAsync(tasks, user, type, location, ct)
    };
}
