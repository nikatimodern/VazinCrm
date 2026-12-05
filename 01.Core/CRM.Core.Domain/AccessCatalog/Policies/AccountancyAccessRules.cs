#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Deals.Enums;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class AccountancyAccessRules
{
    public static System.Collections.Generic.IReadOnlyList<string> DestinationActions { get; } =
        System.Array.AsReadOnly(new[] { "ExportExternal", "EditExternal", "SynchronizeExternal", "DeleteExternal" });

    public static string DestinationMaintenanceAction(bool edit) => edit ? "EditExternal" : "DeleteExternal";

    public static Expression<Func<Accountancy, bool>> For(DealOwnerAccess owners, string action)
    {
        if (action is not ("Edit" or "Delete")) return DocumentOwnerAccessRules.For<Accountancy>(owners);
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        // Non-overridable financial safeguards apply to both mutations. Workflow status
        // is an assignment default in the shared permission-rule catalog, not a role check.
        // Materialized linked records must include Deal; an unloaded relationship fails closed.
        Expression<Func<Accountancy, bool>> filter = row =>
            !row.IsDeleted && !row.FirstAcc && !row.Vosoled &&
            (!row.DealId.HasValue || row.Deal != null) &&
            (row.Deal == null || row.Deal.FinancialStatus != DealFinancialStausEnum.تایید_شده) &&
            (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper())) &&
            !excluded.Contains((row.UserCreatorID ?? "").ToUpper());
        return filter;
    }
}
