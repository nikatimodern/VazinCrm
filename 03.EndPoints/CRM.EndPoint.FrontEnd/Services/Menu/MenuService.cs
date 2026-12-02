using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Security;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using CRM.Core.ApplicationServices.ReleaseNotes.Services;
using CRM.Core.Domain.ReleaseNotes.Repositories;
using CRM.EndPoint.FrontEnd.IServices.Menu;
using CRM.EndPoint.FrontEnd.Models.Menu;

namespace CRM.EndPoint.FrontEnd.Services.Menu;

public class MenuService(
    IServiceProvider serviceProvider,
    MenuDefinitionService definitions,
    MenuBadgeService badges,
    MenuFavoritesService favorites,
    ReleaseNoteAccess releaseNoteAccess,
    IReleaseNoteRepository releaseNotes) : IMenuService
{
    public async Task<List<MenuItem>> GetMenusAsync(ClaimsPrincipal user)
    {
        var catalogViews = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            var scopes = serviceProvider.GetRequiredService<IAccessScopeService>();
            var access = serviceProvider.GetRequiredService<CRM.EndPoint.FrontEnd.Security.DocumentAccessPolicy>();
            foreach (var entry in new[] {
                ("Dashboard", "/Dashboard/Index"), ("Customer", "/Customer/Index"),
                ("Customer", "/Customer/Index?roleType=1"), ("Customer", "/Customer/Index?roleType=2"),
                ("Deal", "/Deal/Index"), ("OrderHead", "/Order/Index"),
                ("SupplyFactor", "/Supply/SupplyFactor"), ("Accountancy", "/Accountancy/Index"),
                ("RequestAmount", "/RequestAmount/Index"), ("Payment", "/Supply/Payment"),
                ("Checkbook", "/Check/Index"), ("Check", "/Check/Received"),
                ("Transfer", "/Transfer/Index"), ("Cash", "/Cash/Index"), ("Cashier", "/Cash/Cashier"),
                ("BaseCash", "/BaseItem/Financial"), ("Warehouse", "/Warehouse/Index"),
                ("WarehouseVoucher", "/Warehouse/Voucher"), ("QualityControl", "/QualityControl/Index"),
                ("ProductAmount", "/Amount/Index"), ("Product", "/Amount/Index"), ("Carizo", "/Carizo/Index"),
                ("Report", "/Report/Index"), ("Contract", "/Contract/Index"),
                ("ReleaseNote", "/ReleaseNotesAdmin/Index"), ("BaseItem", "/BaseItem/Index"),
                ("ASetting", "/Asetting/Index"), ("ExternalSoftware", "/ExternalSoftware/Index"),
                ("BaseDescription", "/PrefactorTerms/Index"), ("Contact", "#settingsPhonebook"),
                ("SystemWarning", "#warnings")
            })
            {
                var allowed = await scopes.GetEffectiveScopeAsync(userId, entry.Item1 + ".View", default) != AccessScopes.None;
                catalogViews[entry.Item2] = allowed && catalogViews.GetValueOrDefault(entry.Item2, true);
            }
            catalogViews["/OverdueDeal/Index"] = await access.HasAnyAsync("Deal", "ViewOverdue", default);
            var canSettings = await access.HasAsync("ASetting", "View", default);
            catalogViews["/AccessCatalogAdmin/Index"] = canSettings && await access.HasAsync("ASetting", "ViewAccess", default);
            catalogViews["/Admin/Index"] = canSettings && await access.HasAsync("ASetting", "ViewUsers", default);
            catalogViews["/RoleManager/Index"] = canSettings && await access.HasAsync("ASetting", "ManageRoles", default);
            catalogViews["/Asetting/RecycleBin"] = await access.HasAsync("ASetting", "View", default) && await access.HasAsync("ASetting", "ViewRecycleBin", default);
            catalogViews["/Taxation"] = await access.HasAsync("ASetting", "View", default) && await access.HasAsync("ASetting", "ManageTaxation", default);
            foreach (var entry in new[] { ("ViewProfit", "/Supply/Profit"), ("ViewDemand", "/Supply/Demand") })
                catalogViews[entry.Item2] = await access.HasAsync("Supply", entry.Item1, default) &&
                    await access.HasAsync("Supply", "View", default) && await access.HasAsync("SupplyFactor", "View", default) &&
                    await access.HasAsync("Accountancy", "View", default);
            catalogViews["/Sms/Index"] = await access.HasAsync("SentSms", "View", default) || await access.HasAsync("ReceivedSms", "View", default);
            catalogViews["/Cartable/Index"] = (await access.GetCartableAccessAsync(default)).CanOpen;
            // Published release history has its own audience filter; this is not the administration grant.
            catalogViews["#releaseNotes"] = true;
        }
        var menus = MenuAccessFilter.Filter(definitions.BuildMenus(user, []), [], catalogViews);
        await SetReleaseVersionAsync(menus);
        await badges.PopulateAsync(menus);
        await favorites.AttachAsync(menus, user);
        return menus;
    }

    private async Task SetReleaseVersionAsync(List<MenuItem> menus)
    {
        var version = menus.FirstOrDefault(item => item.Id == "releaseNotes");
        if (version is null) return;

        var reader = await releaseNoteAccess.ReaderAsync(default);
        var latest = await releaseNotes.GetLatestVisibleVersionInfoAsync(reader, DateTime.UtcNow, default);
        version.Title = latest is null ? "نسخه" : $"نسخه {latest.Version}";
        if (latest?.PublishDate is DateTime publishDate)
            version.Subtitle = CRM.Framework.BaseServices.GetDatePersian(publishDate);
    }
}
