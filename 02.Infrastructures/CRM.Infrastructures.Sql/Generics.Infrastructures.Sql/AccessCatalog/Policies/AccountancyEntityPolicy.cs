#nullable enable
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;

namespace CRM.Infrastructures.Sql.AccessCatalog.Policies;

internal sealed class AccountancyEntityPolicy(AccessPolicyContext context) : EntityAccessPolicy<Accountancy>(context)
{
    protected override async Task<Expression<System.Func<Accountancy, bool>>> FilterAsync(string action, CancellationToken ct)
    {
        if (!AccountancyApprovalAccessRules.IsApprovalAction(action))
            return AccountancyAccessRules.For(await OwnersAsync(action, ct), action);
        var grants = new Dictionary<string, DealOwnerAccess>();
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if (action == "Approve" || action == permission.Action)
                grants.Add(permission.Action, await OwnersAsync(permission.Action, ct));
        return AccountancyApprovalAccessRules.For(grants);
    }
    public override async Task<bool> HasAsync(string action, CancellationToken ct)
    {
        if (action != "Approve") return await base.HasAsync(action, ct);
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if (!await base.HasAsync(permission.Action, ct)) return false;
        return true;
    }
    public override Task<bool> HasAnyAsync(string action, CancellationToken ct) =>
        action == "Approve" ? HasApprovalAsync(null, ct) : base.HasAnyAsync(action, ct);
    public async Task<bool> HasApprovalAsync(bool? financial, CancellationToken ct)
    {
        foreach (var permission in AccountancyApprovalAccessRules.Permissions)
            if ((!financial.HasValue || permission.IsFinancial == financial.Value) &&
                await base.HasAnyAsync(permission.Action, ct)) return true;
        return false;
    }
}
