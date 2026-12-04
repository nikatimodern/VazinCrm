using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Modules;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

/// <summary>Widget grants and source dependencies are shared by endpoints, Razor and client state.</summary>
internal sealed class DashboardEntityPolicy(AccessPolicyContext context, EntityPolicyRegistry policies)
    : CatalogEntityPolicy(context, "Dashboard")
{
    public override async Task<bool> HasCapabilityAsync(string action, CancellationToken ct)
    {
        if (!await HasAsync("View", ct)) return false;
        if (action == "View") return true;
        if (Dashboard.SupportsScope(action))
        {
            if (!await HasAnyAsync(action, ct)) return false;
        }
        else if (!await HasAsync(action, ct)) return false;
        switch (action)
        {
            case "ViewSales":
                return await policies.HasViewAsync("Factor", ct);
            case "ViewSalesDetails":
                return await HasCapabilityAsync("ViewSales", ct);
            case "ViewOrders":
                return await policies.HasViewAsync("OrderHead", ct);
            case "ViewCustomers":
                return await policies.HasViewAsync("Customer", ct) && await policies.HasViewAsync("Factor", ct);
            case "ViewReportCount":
                return await policies.HasViewAsync("Report", ct);
            case "ViewReports":
                return true; // Its source permission is enforced by the shared rule catalog.
            case "ViewTasks":
                return await policies.HasViewAsync("Carizo", ct);
            case "ViewBankBalance":
            case "ViewReceivables":
            case "ViewPayables":
                foreach (var entity in new[] { "Accountancy", "Factor", "SupplyFactor", "Payment" })
                    if (!await policies.HasAsync(entity, "View", ct)) return false;
                return true;
            case "ViewLogs":
                return await policies.HasAsync("LogSystem", "View", ct);
            case "ViewLogDetails":
                return await HasCapabilityAsync("ViewLogs", ct) && await policies.HasAsync("LogSystem", "ViewDetails", ct);
            default:
                return false;
        }
    }
}
