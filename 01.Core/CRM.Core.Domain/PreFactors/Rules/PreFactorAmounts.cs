using System;
using System.Linq;
using CRM.Core.Domain.Factors;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Supplies.Rules;

namespace CRM.Core.Domain.PreFactors.Rules;

/// <summary>Authoritative item-level pre-factor pricing, shared by registration and later recalculation.</summary>
public static class PreFactorAmounts
{
    public static PreFactor Recalculate(PreFactor row, int taxPercent, bool taxAfterDiscount)
    {
        if (row.PreFactorItems == null)
            throw new InvalidOperationException("Pre-factor items must be loaded before recalculation.");
        var official = row.OfficialType == 1;
        decimal gross = 0, discount = 0, tax = 0, final = 0;
        foreach (var item in row.PreFactorItems.Where(item => !item.IsDeleted))
        {
            if (!SupplyAllocationRules.TryParseSalesWeight(item.WeightCount, out var weight) ||
                !SupplyAllocationRules.IsValidWeight(weight))
                throw new InvalidOperationException("مقدار قلم باید مثبت و حداکثر چهار رقم اعشار داشته باشد.");
            var itemGross = InvoiceAmounts.Gross(weight, item.UnitAmount);
            item.Discount = Math.Min(Math.Max(0, Math.Round(item.Discount)), itemGross);
            item.TaxAmount = official ? InvoiceAmounts.Tax(itemGross, item.Discount, taxPercent, taxAfterDiscount) : 0;
            item.TotalAmount = Math.Max(0, itemGross - item.Discount + item.TaxAmount);
            gross += itemGross;
            discount += item.Discount;
            tax += item.TaxAmount;
            final += item.TotalAmount;
        }
        row.SumTotalAmount = Math.Round(gross);
        row.Discount = Math.Round(discount);
        row.PercentTax = official ? taxPercent : 0;
        row.TotalTax = Math.Round(tax);
        row.PaymentAmount = Math.Round(final);
        row.SumTotalAmountTax = row.PaymentAmount;
        return row;
    }
}
