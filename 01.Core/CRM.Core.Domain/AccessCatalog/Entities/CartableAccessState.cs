#nullable enable
namespace CRM.Core.Domain.AccessCatalog.Entities;

/// <summary>Permission-driven work queues, shared by navigation, page rendering and live access.</summary>
public sealed class CartableAccessState
{
    public bool CatalogEnforced { get; init; }
    public bool PreFactor { get; init; }
    public bool Factor { get; init; }
    public bool FinancialPreFactor { get; init; }
    public bool SupplyPreFactor { get; init; }
    public bool SalesPreFactor { get; init; }
    public bool FinancialInvoice { get; init; }
    public bool SupplyInvoice { get; init; }
    public bool FinancialRequest { get; init; }
    public bool FinancialDeal { get; init; }
    public bool ManagingRequest { get; init; }
    public bool ManagingTransfer { get; init; }
    public bool CanApproveInvoice { get; init; }
    public bool RequestAmount => FinancialRequest || ManagingRequest;
    public bool Invoice => FinancialInvoice && CanApproveInvoice;
    public bool Financial => FinancialInvoice || FinancialRequest || FinancialDeal;
    public bool Supply => SupplyInvoice;
    public bool Managing => ManagingRequest || ManagingTransfer;
    public bool CanOpen => PreFactor || Factor || Invoice || FinancialRequest || FinancialDeal || Managing;
    public string? PreferredTab => PreFactor && (SalesPreFactor || SupplyPreFactor || FinancialPreFactor) ? "TPreFactorsId" :
        Invoice ? "TInvoicesId" : FinancialRequest ? "TFinancialExpertId" :
        FinancialDeal ? "TDealsId" : ManagingRequest ? "TManagingDirectorId" :
        ManagingTransfer ? "TTransfersId" : PreFactor || Factor ? "TPrefactorFactorId" : null;
}
