#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.RequestAmounts.Enums;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class RequestAmountAccessRules
{
    public static Expression<Func<RequestAmount, bool>> For(DealOwnerAccess owners, string action)
    {
        if (action != "ChangeDocType") return DocumentOwnerAccessRules.For<RequestAmount>(owners);
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        Expression<Func<RequestAmount, bool>> filter = row =>
            (row.RequestStatus == RequestStatusEnum.در_انتظار_تایید_مدیرعامل ||
             row.RequestStatus == RequestStatusEnum.در_انتظار_پرداخت) &&
            (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper())) &&
            !excluded.Contains((row.UserCreatorID ?? "").ToUpper());
        return filter;
    }
}
