using System;
using System.Linq;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Enum;

namespace CRM.Core.Domain.PreFactors.Rules;

/// <summary>Business workflow rules, independent of grants and presentation context.</summary>
public static class PreFactorWorkflowRules
{
    public static bool CanPerform(PreFactor row, string operation)
    {
        if (row.IsDeleted) return false;
        return operation switch
        {
            "AssignTamin" => row.Pftype == 0,
            "ResendTamin" => row.Pftype == 1 && row.UserTaminId.HasValue,
            "ApproveTamin" => row.Pftype == 1,
            "RejectTamin" => row.Pftype is 1 or 2 or 3,
            "UndoTamin" => row.Pftype is 2 or 3,
            "SendToCustomer" => row.Pftype is 2 or 3,
            "ApproveCustomerManual" => row.Pftype == 3,
            "ApproveSales" or "RejectSales" => row.Pftype == 4,
            "ApproveFinancial" => row.Pftype == 5 && row.AcceptedFinancial != true,
            "RejectFinancial" => (row.Pftype == 5 && row.AcceptedFinancial == null)
                || (row.Pftype == 6 && row.AcceptedFinancial == true),
            "UndoFinancial" => row.Pftype == 6 && row.AcceptedFinancial == true,
            "Complete" => row.Pftype == 6,
            "UndoComplete" => row.Pftype == 7,
            "Close" => row.Pftype is 4 or (int)PreFactorEnum.فاقد_اعتبار,
            "RestoreInvalid" => row.Pftype == (int)PreFactorEnum.فاقد_اعتبار,
            "CreateOrder" => row.Pftype is 4 or 5 or 6,
            "CreateFactor" => row.Pftype is 6 or 7,
            "EditSalesAmount" => row.Pftype is >= 1 and <= 7,
            _ => false
        };
    }

    // Compose these predicates before materialization so providers can translate them.
    // The All tab is the authorized base list; the three operational tabs are mutually exclusive.
    public static (IQueryable<PreFactor> Approved, IQueryable<PreFactor> Rejected) ApprovalHistory(
        IQueryable<PreFactor> visible, IQueryable<Guid> pendingIds)
    {
        var history = visible.Where(p => !p.IsDeleted && !pendingIds.Contains(p.Id));
        var approved = history.Where(p => p.Pftype == (int)PreFactorEnum.در_انتظار_تولید ||
            p.Pftype == (int)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد);
        // A return is current only while the last transition is backwards. Legacy stage 10
        // and terminal statuses are not current rejection states.
        var rejected = history.Where(p => p.Pftype >= 0 && p.Pftype <= 5 &&
            (p.AcceptedFinancial == false ||
             (p.HasReturned && p.PrePftype >= 0 && p.PrePftype <= 7 && p.PrePftype > p.Pftype &&
              p.ReturnFromPftype >= 1 && p.ReturnFromPftype <= 6)));
        return (approved, rejected);
    }

    // Terminal statuses do not prove that supply approval was reached.
    public static bool CanPreview(PreFactor row) => row.Pftype is >= 2 and <= 7
        || (row.Pftype > 7 && row.PrePftype is >= 2 and <= 7);

    public static bool AllStatementsApproved(int count, int approved) => count > 0 && approved == count;
    public static bool SalesPaymentSatisfied(bool required, int depositCount) => !required || depositCount > 0;
}
