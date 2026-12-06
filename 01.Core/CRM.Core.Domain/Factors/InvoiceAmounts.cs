using System;

namespace CRM.Core.Domain.Factors;

public static class InvoiceAmounts
{
    public const int Scale = 4;
    public static decimal Round(decimal amount) => decimal.Round(amount, Scale, MidpointRounding.AwayFromZero);
    public static bool FitsScale(decimal amount) => Round(amount) == amount;
    public static decimal Gross(decimal quantity, decimal unitPrice) => Round(quantity * unitPrice);

    // Existing documents were calculated in whole rials. Keep valid historical
    // amounts transferable without silently changing inconsistent documents.
    public static bool MatchesGross(decimal quantity, decimal unitPrice, decimal storedGross)
    {
        var gross = quantity * unitPrice;
        return storedGross == Round(gross)
            || (unitPrice == decimal.Truncate(unitPrice) &&
                (storedGross == decimal.Round(gross, 0, MidpointRounding.AwayFromZero)
                 || storedGross == decimal.Round(gross, 0, MidpointRounding.ToEven)));
    }

    public static decimal Tax(decimal gross, decimal discount, int percent, bool afterDiscount) =>
        Math.Floor((afterDiscount ? Math.Max(0, gross - discount) : gross) * percent / 100m);
}
