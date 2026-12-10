using System;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.Sms.Enums;
using CRM.EndPoint.FrontEnd.IServices.Sms;
using CRM.EndPoint.FrontEnd.Models.Sms;
using CRM.EndPoint.FrontEnd.Services.SignalR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CRM.EndPoint.FrontEnd.Services.Sms;

public class SmsBackgroundService(
    IServiceScopeFactory scopeFactory,
    ISmsQueue smsQueue,
    IHubContext<TaskHub> hub,
    ILogger<SmsBackgroundService> logger) : BackgroundService {
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var job = await smsQueue.DequeueAsync(stoppingToken);

                await ProcessSms(job, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error processing SMS queue job");
            }
        }
    }


    private async Task ProcessSms(SmsJob job, CancellationToken token)
    {
        var notifyUser = !string.IsNullOrEmpty(job.ConnectionId);
        var internalSupplyNotice = job.PatternType == SmsPatternType.AcceptPfactorToTamin;
        job.Mobile = TextService.NormalizeIranMobile(job.Mobile);
        if (!internalSupplyNotice && !TextService.IsValidPhoneNumber(job.Mobile))
        {
            if (notifyUser) await hub.Clients.Client(job.ConnectionId).SendAsync("SmsFailed", "شماره موبایل نامعتبر است", cancellationToken: token);
            return;
        }

        if (notifyUser) await hub.Clients.Client(job.ConnectionId).SendAsync("SmsSending", cancellationToken: token);
        const int maxRetry = 5;

        for (var retry = 1; retry <= maxRetry; retry++)
        {
            try
            {
                // A fresh scope per attempt prevents a queued retry from reusing revoked grants.
                using var scope = scopeFactory.CreateScope();
                if (internalSupplyNotice)
                {
                    var access = scope.ServiceProvider.GetRequiredService<IDocumentAccess>();
                    if (job.PfactorId is not Guid pfId ||
                        !await access.CanNotifyAssignedSupplyExpertAsync(pfId, job.RecipientUserId, token))
                    {
                        if (notifyUser) await hub.Clients.Client(job.ConnectionId).SendAsync("SmsFailed", cancellationToken: token);
                        return;
                    }
                    var users = scope.ServiceProvider.GetRequiredService<IAccountUserRepository>();
                    var recipient = await users.FindByIdAsync(job.RecipientUserId, token);
                    job.Mobile = TextService.NormalizeIranMobile(recipient?.PhoneNumber);
                    if (!TextService.IsValidPhoneNumber(job.Mobile))
                    {
                        if (notifyUser) await hub.Clients.Client(job.ConnectionId).SendAsync("SmsFailed", cancellationToken: token);
                        return;
                    }
                }
                var smsService = scope.ServiceProvider.GetRequiredService<SmsService>();
                var result = await smsService.SendPatternAsync(job);

                if (result.Code == 200)
                {
                    logger.LogInformation("SMS sent successfully. Pattern:{Pattern}", job.PatternType);
                    if (notifyUser) await hub.Clients.Client(job.ConnectionId).SendAsync("SmsSuccess", cancellationToken: token);

                    return;
                }

                logger.LogWarning("SMS failed. Retry:{Retry} Pattern:{Pattern} Code:{Code}", retry, job.PatternType, result.Code);
            }
            catch (Exception ex)
            {
                logger.LogError("SMS error. Retry:{Retry} Pattern:{Pattern} ErrorType:{ErrorType}", retry, job.PatternType, ex.GetType().Name);
            }

            if (retry < maxRetry)
            {
                await Task.Delay(TimeSpan.FromSeconds(retry), token);
            }
        }

        logger.LogError("SMS failed after all retries. Pattern:{Pattern}", job.PatternType);
        if (notifyUser) await hub.Clients.Client(job.ConnectionId).SendAsync("SmsFailed", cancellationToken: token);
    }
}