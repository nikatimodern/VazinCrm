using System;
using System.Linq;
using CRM.Core.Domain.Factors;
using CRM.Core.Domain.Supplies.Entities;

namespace CRM.Core.Domain.Supplies.Rules;

public static class SupplyInvoiceAmounts
{
    private static bool IsWholeAmount(decimal value) => decimal.Truncate(value) == value;

    // Do not change previously stored totals or silently round incoming quantities.
    public static string Validate(SupplyFactor factor, bool allowLegacy = false)
    {
        if (factor?.Items == null || factor.Items.Any(item => item == null))
            return "اقلام فاکتور تامین معتبر نیستند.";

        var rows = factor.Items.Where(item => !item.IsDeleted).ToList();
        if (rows.Count == 0)
            return "فاکتور تامین باید حداقل یک قلم فعال داشته باشد.";

        decimal grossTotal = 0, discountTotal = 0, taxTotal = 0, netTotal = 0;
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (!SupplyAllocationRules.IsValidWeight(row.WeightCount)
                || row.UnitAmount < 0 || row.Discount < 0 || row.TaxAmount < 0 || row.TotalAmount < 0
                || !IsWholeAmount(row.UnitAmount) || !IsWholeAmount(row.Discount)
                || !IsWholeAmount(row.TaxAmount) || !IsWholeAmount(row.TotalAmount))
                return $"مقدار یا مبلغ ردیف {index + 1} معتبر نیست؛ مقدار حداکثر چهار رقم اعشار و مبلغ بدون اعشار باشد.";

            var gross = row.TotalAmount + row.Discount - row.TaxAmount;
            var expected = decimal.Round(row.WeightCount * row.UnitAmount, 0, MidpointRounding.AwayFromZero);
            if (row.Discount > gross || (gross != expected
                && !(allowLegacy && row.Id != Guid.Empty && InvoiceAmounts.Gross(row.WeightCount, row.UnitAmount) == gross)))
                return $"مقدار، قیمت و مبلغ ردیف {index + 1} با هم تطبیق ندارند.";

            grossTotal += gross;
            discountTotal += row.Discount;
            taxTotal += row.TaxAmount;
            netTotal += row.TotalAmount;
        }

        return grossTotal != factor.SumTotalAmount || discountTotal != factor.Discount ||
            taxTotal != factor.TotalTax || netTotal != factor.PaymentAmount
            ? "جمع اقلام با مبلغ فاکتور تامین تطبیق ندارد." : null;
    }
}
