using System.Reflection;
using CRM.EndPoint.FrontEnd.Controllers;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed class MutationEndpointSecurityTests
{
    [Theory]
    [InlineData(typeof(PushController), nameof(PushController.Subscribe))]
    [InlineData(typeof(FactorController), nameof(FactorController.SendToCustomer))]
    [InlineData(typeof(FactorController), nameof(FactorController.UtaminReg))]
    [InlineData(typeof(FactorController), nameof(FactorController.ResendRegUtamin))]
    [InlineData(typeof(AccountController), nameof(AccountController.UpPersonSetting))]
    [InlineData(typeof(AccountancyController), nameof(AccountancyController.RemoveVosolInvoice))]
    [InlineData(typeof(AccountancyController), nameof(AccountancyController.RemoveTransferInvoice))]
    [InlineData(typeof(AccountancyController), nameof(AccountancyController.AddAccountancyTransfer))]
    [InlineData(typeof(FactorController), nameof(FactorController.VosolCheckInvoice))]
    [InlineData(typeof(ASettingController), nameof(ASettingController.RestoreEntity))]
    public void SensitiveMutationsRequirePostAndAntiforgery(Type controller, string action)
    {
        var method = controller.GetMethod(action);
        Assert.NotNull(method);
        Assert.NotNull(method!.GetCustomAttribute<HttpPostAttribute>());
        Assert.Null(method.GetCustomAttribute<HttpGetAttribute>());
        Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }
}
