using System;

namespace CRM.Core.Domain.HumanResources.Services;

public enum HrDirectoryFilter { All, Employed, Ended, MissingContract, Expiring, MissingOrganization, NoContract, Expired, UnknownEmployment, AssignedOrganization }
public enum HrContractGap { None, NotRecorded, Draft, Cancelled, Terminated, Upcoming, Expired, Other }

public sealed record HrDirectoryIndicators(Guid EmployeeId, bool Employed, bool PreviouslyEmployed,
    bool CanViewContracts, bool ValidContract, bool ExpiredContract, bool ExpiringContract,
    bool HasAssignment, bool HasContract, bool HasDraft, bool HasCancelled, bool HasTerminated, bool HasUpcoming)
{
    public HrContractGap ContractGap => !Employed || !CanViewContracts || ValidContract ? HrContractGap.None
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
        HrDirectoryFilter.Expiring => Employed && CanViewContracts && ExpiringContract,
        HrDirectoryFilter.MissingOrganization => Employed && !HasAssignment,
        HrDirectoryFilter.AssignedOrganization => Employed && HasAssignment,
        HrDirectoryFilter.NoContract => ContractGap is not (HrContractGap.None or HrContractGap.Expired),
        HrDirectoryFilter.Expired => ContractGap == HrContractGap.Expired,
        _ => true
    };
}
