using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace CRM.EndPoint.FrontEnd.Security;

/// <summary>Compatibility adapter; widget decisions belong to the registered Dashboard policy.</summary>
public static class DashboardAccess
{
    public static Task<bool> CanAsync(DocumentAccessPolicy access, ClaimsPrincipal user, string key, CancellationToken ct) =>
        access.HasCapabilityAsync("Dashboard", key, ct);
}
