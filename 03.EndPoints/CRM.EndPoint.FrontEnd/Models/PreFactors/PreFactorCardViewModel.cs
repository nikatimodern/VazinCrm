#nullable enable
using System;
using System.Collections.Generic;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Repositories;

namespace CRM.EndPoint.FrontEnd.Models.PreFactors;

/// <summary>Presentation snapshot with optional shared financial and document details.</summary>
public sealed record PreFactorCardViewModel(
    Guid Id,
    int SerialNumber,
    int? DealSerialNumber,
    string? Date,
    string? ValidityDate,
    string? AcceptedDateText,
    bool Accepted,
    Guid? CustomerId,
    string? LinkedCustomerCode,
    string? StoredCustomerCode,
    string? CustomerName,
    string? AgentName,
    string? SalesExpert,
    string? SupplyExpert,
    int Stage,
    int? PreviousStage,
    string? StatusText,
    bool HasReturned,
    int? ReturnFromStage,
    bool IsDeleted,
    bool IsDealClosed,
    string Currency,
    PreFactorCardSourceAmounts SourceAmounts)
{
    public PreFactorCardDetails? Details { get; init; }
}

/// <summary>Raw entity values, not a canonical financial calculation or an authorization decision.</summary>
public sealed record PreFactorCardSourceAmounts(
    decimal SumTotalAmount,
    decimal TotalTax,
    decimal Discount,
    decimal SumTotalAmountTax,
    decimal PaymentAmount,
    decimal ReceivedAmount);

/// <summary>Request-local preparation result. Legacy partials still require the original authorized rows.</summary>
public sealed record PreFactorCardBatch(
    IReadOnlyList<PreFactor> Rows,
    IReadOnlyDictionary<Guid, PreFactorCardViewModel> Cards,
    Dictionary<string, IReadOnlySet<Guid>> Actions,
    IReadOnlySet<Guid> VisibleCustomerIds);
