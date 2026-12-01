#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.CallRecordings.Entities;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.Orders.Entities;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.RequestAmounts.Enums;
using CRM.Framework.Domain;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class DocumentOwnerAccessRules
{
    public static Expression<Func<T, bool>> For<T>(DealOwnerAccess owners, string action = "View") where T : BaseEntity
    {
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();

        if (typeof(T) == typeof(Accountancy) && action == "Edit")
        {
            // Materialized linked records must include Deal; an unloaded relationship fails closed.
            Expression<Func<Accountancy, bool>> filter = row =>
                !row.FirstAcc && !row.Vosoled &&
                (row.Status == AccStatusEnum.ثبت_اولیه || row.Status == AccStatusEnum.رد_شده) &&
                (!row.DealId.HasValue || row.Deal != null) &&
                (row.Deal == null || row.Deal.FinancialStatus != DealFinancialStausEnum.تایید_شده) &&
                (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper())) &&
                !excluded.Contains((row.UserCreatorID ?? "").ToUpper());
            return (Expression<Func<T, bool>>)(object)filter;
        }
        if (typeof(T) == typeof(RequestAmount) && action == "ChangeDocType")
        {
            Expression<Func<RequestAmount, bool>> filter = row =>
                (row.RequestStatus == RequestStatusEnum.در_انتظار_تایید_مدیرعامل ||
                 row.RequestStatus == RequestStatusEnum.در_انتظار_پرداخت) &&
                (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper())) &&
                !excluded.Contains((row.UserCreatorID ?? "").ToUpper());
            return (Expression<Func<T, bool>>)(object)filter;
        }
        if (typeof(T) == typeof(OrderHead))
        {
            var allowedIds = ToGuids(allowed);
            var excludedIds = ToGuids(excluded);
            Expression<Func<OrderHead, bool>> filter = row =>
                (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper()) ||
                 (row.UserTaminId.HasValue && allowedIds.Contains(row.UserTaminId.Value))) &&
                !excluded.Contains((row.UserCreatorID ?? "").ToUpper()) &&
                (!row.UserTaminId.HasValue || !excludedIds.Contains(row.UserTaminId.Value));
            return (Expression<Func<T, bool>>)(object)filter;
        }
        if (typeof(T) == typeof(Cashier))
        {
            var allowedIds = ToGuids(allowed);
            var excludedIds = ToGuids(excluded);
            Expression<Func<Cashier, bool>> filter = row =>
                (unrestricted || allowedIds.Contains(row.UserId)) && !excludedIds.Contains(row.UserId);
            return (Expression<Func<T, bool>>)(object)filter;
        }
        if (typeof(T) == typeof(CallRecording))
        {
            Expression<Func<CallRecording, bool>> filter = row =>
                (unrestricted || allowed.Contains((row.DestinationUserId ?? "").ToUpper()) ||
                 row.Participants.Any(person => allowed.Contains((person.UserId ?? "").ToUpper()))) &&
                !excluded.Contains((row.DestinationUserId ?? "").ToUpper()) &&
                !row.Participants.Any(person => excluded.Contains((person.UserId ?? "").ToUpper()));
            return (Expression<Func<T, bool>>)(object)filter;
        }
        return row => (unrestricted || allowed.Contains((row.UserCreatorID ?? "").ToUpper())) &&
                      !excluded.Contains((row.UserCreatorID ?? "").ToUpper());
    }

    private static Guid[] ToGuids(string[] ids) =>
        ids.Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse).ToArray();
}
