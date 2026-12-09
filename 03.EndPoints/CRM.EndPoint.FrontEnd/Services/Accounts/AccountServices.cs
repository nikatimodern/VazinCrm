#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Accounts.Abstractions;
using CRM.Core.ApplicationServices.Accounts.Dtos;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Core.Domain.Sms.Enums;
using CRM.EndPoint.FrontEnd.IServices.Sms;
using CRM.EndPoint.FrontEnd.Services.Images;
using Microsoft.AspNetCore.Hosting;
using CRM.EndPoint.FrontEnd.Models.Sms;
using CRM.EndPoint.FrontEnd.Services.LogSystem;
using CRM.EndPoint.FrontEnd.Services.SignalR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
namespace CRM.EndPoint.FrontEnd.Services.Accounts;

public sealed class AccountRequestContext(IHttpContextAccessor accessor, SignInManager<AppUser> signIn) : IAccountRequestContext
{
    private HttpContext Context => accessor.HttpContext ?? throw new InvalidOperationException("An HTTP request is required.");
    public string? UserId => signIn.UserManager.GetUserId(Context.User);
    public string? RemoteIp => Context.Connection.RemoteIpAddress?.ToString();
    public string UserAgent => Context.Request.Headers.UserAgent.ToString();
    public string? GetSession(string key) => Context.Session.GetString(key);
    public void SetSession(string key, string value) => Context.Session.SetString(key, value);
    public void ClearSession() => Context.Session.Clear();
}
public sealed class AccountAuthentication(SignInManager<AppUser> signIn, HubSessionValidation sessions) : IAccountAuthentication
{
    public async Task<AccountSignInResult> CheckPasswordAsync(AppUser user, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Validate using Identity's security checks without signing in or touching Identity's failure counter.
        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: false);
        // Preserve the two-factor requirement enforced by PasswordSignInAsync.
        var requiresTwoFactor = result.Succeeded
            && await signIn.IsTwoFactorEnabledAsync(user)
            && !await signIn.IsTwoFactorClientRememberedAsync(user);
        return new(result.Succeeded, result.IsLockedOut, requiresTwoFactor);
    }
    public async Task SignInAsync(AppUser user, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await signIn.SignInAsync(user, new AuthenticationProperties { AllowRefresh = true, IsPersistent = true, ExpiresUtc = expiresAt });
    }
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await signIn.SignOutAsync();
    }

    public async Task RevokeSessionsAsync(AppUser user)
    {
        sessions.RevokeStaleConnections(user.Id, user.SecurityStamp);
        await signIn.SignOutAsync();
        await signIn.ForgetTwoFactorClientAsync();
    }
}
public sealed class AccountAudit(LogSystemService log, IAccountRepository repository, ILogger<AccountAudit> logger) : IAccountAudit
{
    public async Task WriteAsync(AppUser user, AccountAuditAction action, string? details, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var logAction = action switch {
            AccountAuditAction.Login => LogActionEnum.ورود_کاربر,
            AccountAuditAction.Logout => LogActionEnum.خروج_کاربر,
            AccountAuditAction.Created => LogActionEnum.ثبت,
            AccountAuditAction.PasswordReset or AccountAuditAction.PasswordChanged => LogActionEnum.ویرایش,
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        var entry = await log.LogChange(user, null, logAction, user, null, details);
        if (action != AccountAuditAction.PasswordChanged)
            return;

        try
        {
            if (entry is not null)
            {
                await repository.SaveChangesAsync(cancellationToken);
                return;
            }
        }
        catch (Exception)
        {
            // CRM history and Identity use separate databases. Keep a safe audit fallback.
        }

        logger.LogError("Password changed for user {UserId} at {ChangedAtUtc}; CRM audit could not be saved.",
            user.Id, entry?.ChangeTime.ToUniversalTime() ?? DateTime.UtcNow);
    }
}
public sealed class AccountOtpDelivery(ISmsQueue queue) : IAccountOtpDelivery
{
    public Task SendAsync(string mobile, string code, bool forgot, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return queue.QueueAsync(new SmsJob { PatternType = forgot ? SmsPatternType.OtpForgot : SmsPatternType.OtpLogin, Mobile = mobile, Code = code });
    }
}
public sealed class AccountImages(IWebHostEnvironment environment, ILogger<AccountImages> logger) : IAccountImages
{
    private const string UrlPrefix = "/Uploaded/UserImg/";
    private string DirectoryPath => Path.Combine(environment.WebRootPath, "Uploaded", "UserImg");

    public AccountImageResult Save(AccountUpload upload)
    {
        var compressed = ImageOptimizer.OptimizeSquareWebp(upload.Contents, ImageOptimizationOptions.Profile);
        Directory.CreateDirectory(DirectoryPath);
        var fileName = Guid.NewGuid().ToString("D") + ".webp";
        var filePath = Path.Combine(DirectoryPath, fileName);
        try
        {
            using var stream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(compressed);
        }
        catch
        {
            Delete(UrlPrefix + fileName);
            throw;
        }
        return new(compressed, UrlPrefix + fileName);
    }

    public void Delete(string? url)
    {
        if (url is null || !url.StartsWith(UrlPrefix, StringComparison.OrdinalIgnoreCase)) return;
        var name = url[UrlPrefix.Length..];
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "D", out _) ||
            name != Path.GetFileName(name) || name.Contains('/') || name.Contains('\\') ||
            Path.GetExtension(name).ToLowerInvariant() is not (".jpg" or ".jpeg" or ".png" or ".webp"))
            return;

        try
        {
            File.Delete(Path.Combine(DirectoryPath, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Unable to clean up a profile image.");
        }
    }
}
public sealed class AccountNotifications(IHubContext<TaskHub> hub) : IAccountNotifications
{
    public Task AccessDeniedAsync(string userId, CancellationToken cancellationToken) =>
        hub.Clients.User(userId).SendAsync("ShowAccessDeniedMessage", "شما به این صفحه دسترسی ندارید!", cancellationToken);
}
