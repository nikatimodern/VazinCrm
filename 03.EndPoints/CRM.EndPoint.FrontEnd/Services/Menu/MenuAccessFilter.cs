using System.Collections.Generic;
using System.Linq;
using CRM.EndPoint.FrontEnd.Models.Menu;
namespace CRM.EndPoint.FrontEnd.Services.Menu;

internal static class MenuAccessFilter
{
    internal static List<MenuItem> Filter(List<MenuItem> menus, HashSet<string> userRoles, IReadOnlyDictionary<string, bool>? catalogViews = null) =>
        FilterItems(menus, catalogViews ?? new Dictionary<string, bool>());

    private static List<MenuItem> FilterItems(List<MenuItem> items, IReadOnlyDictionary<string, bool> grants)
    {
        var result = new List<MenuItem>();
        foreach (var item in items ?? [])
        {
            var key = string.IsNullOrEmpty(item.Url) ? "#" + item.Id : item.Url;
            var allowed = grants.TryGetValue(key, out var granted) && granted;
            item.SubItems = FilterItems(item.SubItems, grants);
            var hasAction = !string.IsNullOrEmpty(item.Url) || !string.IsNullOrEmpty(item.OnClick);
            if (item.Id == "settings" ? item.SubItems.Count > 0 : hasAction ? allowed : item.SubItems.Count > 0)
                result.Add(item);
        }
        return result.OrderBy(x => x.DisplayOrder).ToList();
    }
}
