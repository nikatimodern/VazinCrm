using CRM.Core.ApplicationServices.Security;
using System.Linq;
using System.Reflection;
using System.Security.Claims;

namespace CRM.EndPoint.FrontEnd.Services.Extensions;

public static class ClaimsPrincipalExtensions {
    extension(ClaimsPrincipal user) {
        public string GetUserId() => user.FindFirstValue(ClaimTypes.NameIdentifier);

        public string[] GetRoleNames()
        {
            var roleMap = typeof(AppRoles)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .ToDictionary(x => x.GetValue(null)?.ToString(), x => x.Name);

            return user.Claims
                .Where(c => c.Type == ClaimTypes.Role)
                .Select(c => roleMap.TryGetValue(c.Value, out var roleName) ? roleName : null)
                .Where(x => x != null)
                .ToArray();
        }
    }
}