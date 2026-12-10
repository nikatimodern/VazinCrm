#nullable enable
namespace CRM.Core.Domain.AccessCatalog.Entities;

/// <summary>Permission-driven work queues, shared by navigation, page rendering and live access.</summary>
public sealed class CartableAccessState
{
    public bool PreFactor { get; init; }
    public bool Factor { get; init; }
    public bool CanApprovePreFactorFinancial { get; init; }
    public bool CanApprovePreFactorSupply { get; init; }
    public bool CanApprovePreFactorSales { get; init; }
    public bool CanViewAccountancy { get; init; }
    public bool CanPayRequestAmount { get; init; }
    public bool CanApproveDealFinancial { get; init; }
    public bool CanApproveRequestAmount { get; init; }
    public bool CanApproveTransfer { get; init; }
    public bool CanApproveAccountancy { get; init; }
    public bool RequestAmount => CanPayRequestAmount || CanApproveRequestAmount;
    public bool Invoice => CanViewAccountancy && CanApproveAccountancy;
    public bool CanOpen => PreFactor || Factor || Invoice || RequestAmount || CanApproveDealFinancial || CanApproveTransfer;
    public string? PreferredTab => PreFactor && (CanApprovePreFactorSales || CanApprovePreFactorSupply || CanApprovePreFactorFinancial) ? "TPrefactorFactorId" :
        Invoice ? "TInvoicesId" : RequestAmount ? "TRequestAmountsId" :
        CanApproveDealFinancial ? "TDealsId" :
        CanApproveTransfer ? "TTransfersId" : PreFactor || Factor ? "TPrefactorFactorId" : null;
}
