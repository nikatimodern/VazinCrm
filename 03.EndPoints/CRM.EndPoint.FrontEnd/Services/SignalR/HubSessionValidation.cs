#nullable enable
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using CRM.EndPoint.FrontEnd.Services.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CRM.EndPoint.FrontEnd.Services.SignalR;

public sealed class HubSessionValidation(
    IServiceScopeFactory scopes,
    IOptions<IdentityOptions> identity,
    ILogger<HubSessionValidation> logger) : BackgroundService, IHubFilter
{
    private readonly ConcurrentDictionary<HubCallerContext, (string UserId, string Stamp)> connections = new();

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        var connection = context.Context;
        var claims = identity.Value.ClaimsIdentity;
        var userId = connection.User?.FindFirstValue(claims.UserIdClaimType);
        var stamp = connection.User?.FindFirstValue(claims.SecurityStampClaimType);
        if (userId is null || stamp is null)
        {
            connection.Abort();
            return;
        }

        connections[connection] = (userId, stamp);
        if (await IsCurrentAsync(connection.User, connection.ConnectionAborted))
            await next(context);
        else
            connection.Abort();
    }

    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        connections.TryRemove(context.Context, out _);
        return next(context, exception);
    }

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        if (await IsCurrentAsync(context.Context.User, context.Context.ConnectionAborted))
            return await next(context);

        context.Context.Abort();
        throw new HubException("نشست کاربری منقضی شده است.");
    }

    public void RevokeStaleConnections(string userId, string? currentStamp)
    {
        foreach (var (connection, session) in connections)
            if (session.UserId == userId && session.Stamp != currentStamp)
                connection.Abort();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Revalidate idle connections too, including changes committed by other app instances.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                foreach (var group in connections.ToArray().GroupBy(entry => entry.Value))
                {
                    if (await IsCurrentAsync(group.First().Key.User, stoppingToken))
                        continue;

                    foreach (var entry in group)
                        entry.Key.Abort();
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is shutting down.
        }
    }

    private async Task<bool> IsCurrentAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var stamps = scope.ServiceProvider.GetRequiredService<AccountSessionStamp>();
            return await stamps.IsCurrentAsync(principal, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception)
        {
            logger.LogWarning("SignalR session validation failed ({ErrorType}).", exception.GetType().Name);
            return false;
        }
    }
}
