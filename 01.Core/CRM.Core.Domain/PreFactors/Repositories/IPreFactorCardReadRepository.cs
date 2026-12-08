#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CRM.Core.Domain.PreFactors.Repositories;

public enum PreFactorStatementState { Empty, Approved, Pending, Rejected }
public enum PreFactorSupplyState { Unregistered, Partial, Complete }

public sealed record PreFactorSupplySummary(decimal TotalAmount, int RequiredItems, int CoveredItems, int SupplyCount)
{
    public PreFactorSupplyState State => SupplyCount == 0 ? PreFactorSupplyState.Unregistered
        : CoveredItems != RequiredItems ? PreFactorSupplyState.Partial : PreFactorSupplyState.Complete;
}

public sealed record PreFactorCardDetails(
    decimal FinalAmount, decimal PaidAmount, int StatementCount, PreFactorStatementState StatementState,
    PreFactorSupplySummary? Supply, IReadOnlyList<int> OrderNumbers, int ErpInvoiceCount,
    int ExternalInvoiceCount, int? LegacyFirstConnectorInvoiceCount, bool ExternalLookupIncomplete)
{
    // Display counts follow contextual child View; workflow readiness uses the complete active set.
    public int VisibleStatementCount { get; init; }
    public PreFactorStatementState VisibleStatementState { get; init; }
    public bool? DealFinanciallyApproved { get; init; }
    public int DepositCount { get; init; }
    public int AttachmentCount { get; init; }
    public int ExternalTransferCount { get; init; }
    public decimal RemainingAmount => FinalAmount - PaidAmount;
    public bool HasInvoices => ErpInvoiceCount > 0 || ExternalInvoiceCount > 0;
}

/// <summary>Read-only batch projection for visible pre-factors. The repository applies authorization
/// independently, and does not change entities or persisted totals.</summary>
public interface IPreFactorCardReadRepository
{
    Task<IReadOnlyDictionary<Guid, PreFactorCardDetails>> GetAsync(
        IReadOnlyCollection<Guid> ids, bool includeExternal, CancellationToken ct, bool includeDeleted = false);
}
