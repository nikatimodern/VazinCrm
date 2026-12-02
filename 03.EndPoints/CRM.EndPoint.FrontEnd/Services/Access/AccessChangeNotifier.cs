using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.AccessCatalog.Services;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.EndPoint.FrontEnd.Services.SignalR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace CRM.EndPoint.FrontEnd.Services.Access;

/// <summary>Publishes persisted access changes; socket delivery cannot invalidate a successful save.</summary>
public sealed class AccessChangeNotifier(IHubContext<TaskHub> hub, IAccessCatalogRepository audience,
    ILogger<AccessChangeNotifier> logger) : IAccessChangeNotifier
{
    public async Task PublishAsync(string? userId, IReadOnlyList<string>? recipients = null)
    {
        using var delivery = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            var target = !string.IsNullOrWhiteSpace(userId) ? hub.Clients.User(userId) :
                hub.Clients.Users(recipients ?? await audience.GetChangeAudienceAsync(null, null, null, delivery.Token));
            await target.SendCoreAsync("AccessPermissionsChanged",
                [new { kind = userId is null ? "catalog" : "user", revision = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }], delivery.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Access change persisted but SignalR delivery failed.");
        }
    }
}
