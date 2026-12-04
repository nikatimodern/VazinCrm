using System;
using System.Linq;
using CRM.Core.Domain.AppUsers.Entities;
using Microsoft.AspNetCore.Identity;
using CRM.Core.Domain.AccessCatalog.Repositories;
using System.Threading;
using System.Threading.Tasks;
using CRM.EndPoint.FrontEnd.IServices.PushNotification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CRM.EndPoint.FrontEnd.Services.PushNotification;

public class PushBackgroundService : BackgroundService {
    private readonly IPushQueue _queue;
    private readonly IServiceScopeFactory scopeFactory;

    public PushBackgroundService(IPushQueue queue, IServiceScopeFactory scopeFactory)
    {
        _queue = queue;
        this.scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var item = await _queue.DequeueAsync(stoppingToken);

            using var scope = scopeFactory.CreateScope();
            var pushService = scope.ServiceProvider.GetRequiredService<IPushService>();
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                var path = item.Url?.Split('?', '#')[0]?.TrimEnd('/') ?? "";
                var entity = path.Equals("/Chat/Main", StringComparison.OrdinalIgnoreCase) ? "Chat" :
                    path.Equals("/Carizo/Index", StringComparison.OrdinalIgnoreCase) ? "Carizo" : null;
                if (entity != null)
                {
                    if (item.SendToAll || !string.IsNullOrEmpty(item.RoleName) || string.IsNullOrEmpty(item.UserId)) continue;
                    // Generic notice only; record-specific information is fetched through authorized endpoints.
                    item.Title = entity == "Chat" ? "پیام‌رسان" : "کاریز";
                    item.Body = entity == "Chat" ? "پیام جدیدی دارید." : "فعالیت شما تغییر کرد.";
                    item.Tag = entity;
                    item.Sources = [..item.Sources, new(entity)];
                }
                if (item.Sources.Length > 0)
                {
                    if (item.SendToAll) continue;
                    var candidates = !string.IsNullOrEmpty(item.RoleName)
                        ? (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().GetUsersInRoleAsync(item.RoleName)).Select(user => user.Id)
                        : new[] { item.UserId };
                    var access = scope.ServiceProvider.GetRequiredService<IDocumentAccess>();
                    var recipients = await access.AllowedRecipientsAsync(candidates, item.Sources, cts.Token);
                    foreach (var id in recipients)
                        await pushService.SendToUserAsync(id, item.Title, item.Body, item.Url, item.Tag, cts.Token);
                    continue;
                }

                // Every current producer carries a catalog source or a generic workspace notice.
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }
    }
}
