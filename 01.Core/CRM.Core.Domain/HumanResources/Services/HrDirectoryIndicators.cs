using System;

namespace CRM.Core.Domain.HumanResources.Services;

public enum HrDirectoryFilter { All, Employed, Ended, MissingContract, Expiring, MissingOrganization, NoContract, Expired, UnknownEmployment, AssignedOrganization, OtherInvalidContract }
public enum HrContractGap { None, NotRecorded, Draft, Cancelled, Terminated, Upcoming, Expired, Other }

public sealed record HrDirectoryIndicators(Guid EmployeeId, bool Employed, bool PreviouslyEmployed,
    bool CanViewContracts, bool ValidContract, bool ExpiredContract, bool ExpiringContract,
    bool HasAssignment, bool HasContract, bool HasDraft, bool HasCancelled, bool HasTerminated, bool HasUpcoming)
{
    // Review current and unknown employment, but not former employees.
    // Rehired employees remain eligible even if they have an earlier ended period.
    public bool CanReviewContracts => CanViewContracts && (Employed || !PreviouslyEmployed);

    public HrContractGap ContractGap => !CanReviewContracts || ValidContract ? HrContractGap.None
        : ExpiredContract ? HrContractGap.Expired
        : !HasContract ? HrContractGap.NotRecorded
        : HasUpcoming ? HrContractGap.Upcoming
        : HasTerminated ? HrContractGap.Terminated
        : HasDraft ? HrContractGap.Draft
        : HasCancelled ? HrContractGap.Cancelled
        : HrContractGap.Other;

    public bool Matches(HrDirectoryFilter filter) => filter switch
    {
        HrDirectoryFilter.Employed => Employed,
        HrDirectoryFilter.Ended => !Employed && PreviouslyEmployed,
        HrDirectoryFilter.UnknownEmployment => !Employed && !PreviouslyEmployed,
        HrDirectoryFilter.MissingContract => ContractGap != HrContractGap.None,
        HrDirectoryFilter.Expiring => CanReviewContracts && ValidContract && ExpiringContract,
        HrDirectoryFilter.MissingOrganization => !HasAssignment,
        HrDirectoryFilter.AssignedOrganization => HasAssignment,
        HrDirectoryFilter.NoContract => ContractGap == HrContractGap.NotRecorded,
        HrDirectoryFilter.Expired => ContractGap == HrContractGap.Expired,
        HrDirectoryFilter.OtherInvalidContract => ContractGap is not (HrContractGap.None or HrContractGap.NotRecorded or HrContractGap.Expired),
        _ => true
    };
}
