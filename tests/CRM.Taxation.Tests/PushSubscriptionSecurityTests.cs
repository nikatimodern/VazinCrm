using System.Reflection;
using CRM.Core.Domain.WebPushSubscriptions.Entities;
using CRM.EndPoint.FrontEnd.Controllers;
using CRM.EndPoint.FrontEnd.Models.PushNotification;
using CRM.EndPoint.FrontEnd.Services.PushNotification;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed class PushSubscriptionSecurityTests
{
    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/example", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/example", true)]
    [InlineData("https://web.push.apple.com/example", true)]
    [InlineData("https://wns2.notify.windows.com/example", true)]
    [InlineData("https://fcm.googleapis.com.example.invalid/path", false)]
    [InlineData("https://fakepush.apple.com/path", false)]
    [InlineData("http://fcm.googleapis.com/path", false)]
    [InlineData("https://fcm.googleapis.com:444/path", false)]
    [InlineData("https://fcm.googleapis.com@localhost/path", false)]
    [InlineData("https://127.0.0.1/path", false)]
    [InlineData("https://fcm.googleapis.com/path#fragment", false)]
    public void DestinationIsRestrictedToBrowserProviders(string endpoint, bool permitted) =>
        Assert.Equal(permitted, PushSubscriptionRules.IsAllowedEndpoint(endpoint));

    [Fact]
    public void RebindingRequiresExistingKeysOrCurrentOwner()
    {
        var key = new byte[65]; key[0] = 4;
        string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var model = new PushSubscriptionDto
        {
            Endpoint = "https://fcm.googleapis.com/fcm/send/example",
            Keys = new PushKeys { P256dh = Encode(key), Auth = Encode(new byte[16]) }
        };
        var existing = new WebPushSubscription { UserId = "old", Endpoint = model.Endpoint, P256dh = model.Keys.P256dh, Auth = model.Keys.Auth };
        Assert.True(PushSubscriptionRules.CanBind(existing, model, "new"));
        Assert.False(PushSubscriptionRules.CanBind(existing, model, ""));
        model.Keys.Auth = Encode(Enumerable.Repeat((byte)1, 16).ToArray());
        Assert.False(PushSubscriptionRules.CanBind(existing, model, "new"));
        Assert.True(PushSubscriptionRules.CanBind(existing, model, "old"));
        model.Keys.Auth = "invalid";
        Assert.False(PushSubscriptionRules.CanBind(existing, model, "old"));
        Assert.NotNull(typeof(PushController).GetMethod(nameof(PushController.Subscribe))!.GetCustomAttribute<AuthorizeAttribute>());
    }
}
