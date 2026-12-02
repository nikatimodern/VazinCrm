using CRM.Core.ApplicationServices.AccessCatalog.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CRM.EndPoint.FrontEnd.Controllers;

[Authorize]
[CRM.EndPoint.FrontEnd.Security.CatalogPermission("ASetting", "ManageRoles")]
public sealed class RoleManagerController(AccessCatalogAdministration administration) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View((await administration.RolesAsync(ct)).Select(r => new IdentityRole { Id = r.Id, Name = r.Name }).ToList());

    [HttpGet]
    public IActionResult Create() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string name, CancellationToken ct)
    {
        var result = await administration.SaveRoleAsync(new(null, name, null), ct);
        return result.Status == 200 ? RedirectToAction(nameof(Index)) : StatusCode(result.Status, result.Message);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var preview = await administration.RoleRemovalPreviewAsync(id, ct);
        if (preview is null) return NotFound();
        if (preview.AffectedPermissionCount > 0)
            return BadRequest("برای تعیین تکلیف مجوزهای کاربران، نقش را از مدیریت سطح دسترسی حذف کنید.");
        var result = await administration.DeleteRoleAsync(new(id, preview.RoleName, preview.Revision, []), ct);
        return result.Status == 200 ? RedirectToAction(nameof(Index)) : StatusCode(result.Status, result.Message);
    }
}
