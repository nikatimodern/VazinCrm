#nullable enable
using System;
using System.Linq.Expressions;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;

namespace CRM.Core.Domain.PreFactors.Rules;

/// <summary>One query-translatable definition of the paid amount of a pre-factor.
/// Apply to pre-factor deposits and returns only. Approval status is deliberately not a monetary filter.</summary>
public static class PreFactorPaymentRules
{
    public static Expression<Func<Accountancy, PreFactorPaymentContribution>> Contribution { get; } =
        row => new PreFactorPaymentContribution
        {
            PreFactorId = row.pfid,
            Status = row.Status,
            IsReturn = row.AccType == AcEnum.برگشتی,
            Amount = (row.PayType == PayTypeEnum.چکی && row.Vosoled ||
                      row.PayType == PayTypeEnum.اعتباری && !row.Vosoled ||
                      row.PayType != PayTypeEnum.چکی && row.PayType != PayTypeEnum.اعتباری)
                ? (row.AccType == AcEnum.برگشتی ? row.BackWard ?? 0m : row.credit ?? 0m)
                : 0m
        };
}

public sealed class PreFactorPaymentContribution
{
    public Guid? PreFactorId { get; init; }
    public AccStatusEnum? Status { get; init; }
    public bool IsReturn { get; init; }
    public decimal Amount { get; init; }
}
