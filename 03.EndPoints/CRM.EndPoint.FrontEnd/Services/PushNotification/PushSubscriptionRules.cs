using System;
using CRM.Core.Domain.WebPushSubscriptions.Entities;
using CRM.EndPoint.FrontEnd.Models.PushNotification;

namespace CRM.EndPoint.FrontEnd.Services.PushNotification;

public static class PushSubscriptionRules
{
    public static bool IsAllowedEndpoint(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Length > 500 ||
            !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 ||
            uri.HostNameType != UriHostNameType.Dns ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)) return false;

        var host = uri.IdnHost;
        return host.Equals("fcm.googleapis.com", StringComparison.OrdinalIgnoreCase) ||
            IsProviderHost(host, "push.services.mozilla.com") ||
            IsProviderHost(host, "push.apple.com") ||
            IsProviderHost(host, "notify.windows.com");
    }

    private static bool IsProviderHost(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    public static bool IsValid(PushSubscriptionDto model) =>
        model != null && IsAllowedEndpoint(model.Endpoint) && model.Keys != null &&
        IsKey(model.Keys.P256dh, 65, 200, requireUncompressed: true) &&
        IsKey(model.Keys.Auth, 16, 100);

    private static bool IsKey(string value, int expectedBytes, int maximumLength, bool requireUncompressed = false)
    {
        if (string.IsNullOrEmpty(value) || value.Length > maximumLength) return false;
        foreach (var character in value)
            if (!char.IsAsciiLetterOrDigit(character) && character != '-' && character != '_') return false;
        try
        {
            var padded = value.Replace('-', '+').Replace('_', '/') + new string('=', (4 - value.Length % 4) % 4);
            var bytes = Convert.FromBase64String(padded);
            return bytes.Length == expectedBytes && (!requireUncompressed || bytes[0] == 4);
        }
        catch (FormatException) { return false; }
    }

    public static bool CanBind(WebPushSubscription existing, PushSubscriptionDto model, string userId) =>
        !string.IsNullOrWhiteSpace(userId) && IsValid(model) &&
        (existing == null || string.Equals(existing.UserId, userId, StringComparison.Ordinal) ||
            (string.Equals(existing.P256dh, model.Keys.P256dh, StringComparison.Ordinal) &&
             string.Equals(existing.Auth, model.Keys.Auth, StringComparison.Ordinal)));
}
