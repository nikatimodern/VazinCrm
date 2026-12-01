#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    private async Task<RecordAccessRule<Accountancy>> AccountancyApprovalRuleAsync(string action, CancellationToken ct)
    {
        var key = (typeof(Accountancy), "Accountancy." + action);
        if (recordRules.TryGetValue(key, out var cached)) return (RecordAccessRule<Accountancy>)cached;
        var grants = new Dictionary<string, DealOwnerAccess>();
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if (action == "Approve" || action == permission.Action)
                grants.Add(permission.Action, await OwnersAsync("Accountancy." + permission.Action, ct));
        var rule = new RecordAccessRule<Accountancy>(AccountancyApprovalAccessRules.For(grants));
        recordRules.Add(key, rule);
        return rule;
    }

    private async Task<bool> HasAccountancyApprovalAsync(bool? financial, CancellationToken ct)
    {
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if ((!financial.HasValue || permission.IsFinancial == financial.Value) &&
                (await OwnersAsync("Accountancy." + permission.Action, ct)).AllowedOwnerIds is not { Length: 0 })
                return true;
        return false;
    }
}
