using System.Security.Claims;

namespace CRM.EndPoint.FrontEnd.Services.Extensions;

public static class ClaimsPrincipalExtensions {
    extension(ClaimsPrincipal user) {
        public string GetUserId() => user.FindFirstValue(ClaimTypes.NameIdentifier);

    }
}
