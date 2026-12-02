using CRM.Core.Domain.AccessCatalog.Repositories;

namespace CRM.Core.ApplicationServices.Security;

/// <summary>Global administration grants; roles never grant authority by themselves.</summary>
public static class AdministrationAccess
{
    public static async Task<bool> HasAsync(IDocumentReadAccess access, string action, CancellationToken ct) =>
        await access.HasAsync("ASetting", "View", ct) && await access.HasAsync("ASetting", action, ct);

    public static async Task DemandAsync(IDocumentReadAccess access, string action, CancellationToken ct)
    {
        if (!await HasAsync(access, "ViewUsers", ct) || !await HasAsync(access, action, ct)) throw new UnauthorizedAccessException();
    }
}
