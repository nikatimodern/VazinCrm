using System.Security.Claims;
using System.Threading.Tasks;
using CRM.EndPoint.FrontEnd.IServices.PushNotification;
using CRM.EndPoint.FrontEnd.Models.PushNotification;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using CRM.EndPoint.FrontEnd.Services.PushNotification;

namespace CRM.EndPoint.FrontEnd.Controllers;

public class PushController(IPushService pushService) : Controller {

    [HttpGet]
    public IActionResult GetPublicKey()
    {
        return Ok(pushService.GetPublicKey());
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Subscribe([FromBody] PushSubscriptionDto model)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
        if (!PushSubscriptionRules.IsValid(model)) return BadRequest();
        if (!await pushService.SubscribeAsync(model, userId)) return Conflict();
        return Ok();
    }

}