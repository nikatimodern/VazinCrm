#nullable enable
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.EndPoint.FrontEnd.Services.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CRM.EndPoint.FrontEnd.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccessLiveController(AccessClientState state, UserManager<AppUser> users,
    SignInManager<AppUser> signInManager) : Controller
{
    [HttpGet]
    public IActionResult Session() => NoContent();

    [HttpGet]
    public async Task<IActionResult> State(CancellationToken ct) => Json(await state.GetAsync(ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sync(CancellationToken ct)
    {
        var current = await state.GetAsync(ct);
        var claimedRoles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).OrderBy(r => r, StringComparer.Ordinal);
        if (!claimedRoles.SequenceEqual(current.Roles))
        {
            var user = await users.GetUserAsync(User);
            if (user == null) return Unauthorized();
            await signInManager.RefreshSignInAsync(user);
        }
        return Json(current);
    }
}
