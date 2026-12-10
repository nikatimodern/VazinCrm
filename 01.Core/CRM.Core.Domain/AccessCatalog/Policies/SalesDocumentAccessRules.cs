#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Enum;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class SalesDocumentAccessRules
{
    public static Expression<Func<PreFactor, bool>> PreFactor(DealOwnerAccess owners, string action, bool bypassDraftStage = false)
    {
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var allowedGuids = ToGuids(allowed);
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        var excludedGuids = ToGuids(excluded);
        var view = action == "View";
        var supply = action is "ApproveTamin" or "RejectTamin" or "EditSupply" or "EditSalesAmount" or "ChangeSupplyExpert";
        var requiresDraft = !bypassDraftStage && action is ("Edit" or "Delete");

        var requiredStage = action switch
        {
            "Complete" => (int?)PreFactorEnum.در_انتظار_تولید,
            "UndoComplete" => (int?)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد,
            "RestoreInvalid" => (int?)PreFactorEnum.فاقد_اعتبار,
            _ => null
        };

        return row => (!requiredStage.HasValue || row.Pftype == requiredStage.Value) &&
                      (!requiresDraft ||
                       row.Pftype == (int)PreFactorEnum.در_انتظار_واگذاری_به_مسئول_تامین ||
                       row.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین) &&
                      (unrestricted ||
                       (!supply && allowed.Contains((row.UserCreatorID ?? "").ToUpper())) ||
                       ((view || supply) && row.UserTaminId.HasValue && allowedGuids.Contains(row.UserTaminId.Value))) &&
                      !excluded.Contains((row.UserCreatorID ?? "").ToUpper()) &&
                      (!row.UserTaminId.HasValue || !excludedGuids.Contains(row.UserTaminId.Value));
    }

    public static Expression<Func<Factor, bool>> Factor(DealOwnerAccess owners, string action)
    {
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var allowedGuids = ToGuids(allowed);
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        var excludedGuids = ToGuids(excluded);
        var view = action == "View";

        return row => (unrestricted || allowed.Contains((row.SelerId ?? "").ToUpper()) || allowed.Contains((row.UserCreatorID ?? "").ToUpper()) ||
                       (view && row.UserTaminId.HasValue && allowedGuids.Contains(row.UserTaminId.Value))) &&
                      !excluded.Contains((row.SelerId ?? "").ToUpper()) && !excluded.Contains((row.UserCreatorID ?? "").ToUpper()) &&
                      (!row.UserTaminId.HasValue || !excludedGuids.Contains(row.UserTaminId.Value));
    }

    private static Guid[] ToGuids(string[] ids) =>
        ids.Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse).ToArray();
}
