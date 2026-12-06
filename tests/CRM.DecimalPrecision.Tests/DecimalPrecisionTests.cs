using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Factors;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Core.Domain.Supplies.Rules;
using CRM.Core.Domain.Taxation;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace CRM.DecimalPrecision.Tests;

public class DecimalPrecisionTests
{
    [Fact]
    public void OriginalSupplyExampleRetainsAllAmounts()
    {
        const decimal quantity = 102.335m, fee = 2900000m, discount = 13489613m;
        var gross = InvoiceAmounts.Gross(quantity, fee);
        var tax = InvoiceAmounts.Tax(gross, discount, 10, true);
        Assert.Equal(296771500m, gross);
        Assert.Equal(28328188m, tax);
        Assert.Equal(311610075m, gross - discount + tax);

        var row = new SupplyFactorItem { Id = Guid.NewGuid(), WeightCount = quantity,
            UnitAmount = fee, Discount = discount, TaxAmount = tax, TotalAmount = gross - discount + tax };
        var source = new SupplyFactor { Items = [row], SumTotalAmount = gross,
            Discount = discount, TotalTax = tax, PaymentAmount = row.TotalAmount };
        Assert.Null(SupplyInvoiceAmounts.Validate(source));
        row.WeightCount = 102.34m;
        Assert.NotNull(SupplyInvoiceAmounts.Validate(source, allowLegacy: true));
    }

    [Fact]
    public void FourPlacePriceAndQuantityAndHistoricRounding()
    {
        Assert.Equal(1.5234m, InvoiceAmounts.Gross(0.1234m, 12.3456m));
        Assert.Equal(0.0001m, InvoiceAmounts.Gross(0.1m, 0.0005m));
        Assert.True(SupplyAllocationRules.IsValidWeight(0.0001m));
        Assert.False(SupplyAllocationRules.IsValidWeight(0.00001m));
        Assert.True(InvoiceAmounts.MatchesGross(1.005m, 100m, 100m));
        Assert.True(InvoiceAmounts.MatchesGross(1.005m, 100m, 101m));
        Assert.False(InvoiceAmounts.MatchesGross(102.34m, 2900000m, 296771500m));
    }

    [Fact]
    public void ErpModelPreservesIntegerCapacityAndProtocolScale()
    {
        using var db = CreateModelOnlyContext();
        Check<Factor>(nameof(Factor.PaymentAmount), 24, 4);
        Check<PreFactorItem>(nameof(PreFactorItem.UnitAmount), 24, 4);
        Check<FactorItem>(nameof(FactorItem.UnitAmount), 24, 4);
        Check<SupplyFactorItem>(nameof(SupplyFactorItem.WeightCount), 20, 4);
        Check<SupplyFactorItem>(nameof(SupplyFactorItem.UnitAmount), 24, 4);
        Check<SupplyFactorItemAllocation>(nameof(SupplyFactorItemAllocation.Weight), 20, 4);
        Check<WarehouseTransaction>(nameof(WarehouseTransaction.Weight), 22, 4);
        Check<Accountancy>(nameof(Accountancy.BackWard), 20, 4);
        Check<TaxPaymentDispatch>(nameof(TaxPaymentDispatch.Amount), 18, 0);

        void Check<T>(string name, int precision, int scale)
        {
            var property = db.Model.FindEntityType(typeof(T))!.FindProperty(name)!;
            Assert.Equal((int?)precision, property.GetPrecision());
            Assert.Equal((int?)scale, property.GetScale());
        }
    }

    [Fact]
    public void MigrationCanGenerateForwardAndGuardedRollbackScriptsWithoutConnecting()
    {
        using var db = CreateModelOnlyContext();
        const string previous = "20261130130000_AddExternalFactorApprovalSetting";
        const string current = "20261206110000_ExpandErpDecimalPrecision";
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript(previous, current);
        Assert.Contains("ALTER TABLE [SupplyFactorItems] ALTER COLUMN [WeightCount] decimal(20,4)", up);
        Assert.Contains("ALTER TABLE [Factors] ALTER COLUMN [PaymentAmount] decimal(24,4)", up);
        Assert.DoesNotContain("DROP TABLE", up);
        var down = migrator.GenerateScript(current, previous);
        Assert.Contains("Rollback would lose fractional data", down);
        Assert.Contains("ROUND([WeightCount], 2, 1)", down);
    }

    private static CRMContextDb CreateModelOnlyContext() => new(
        new DbContextOptionsBuilder<CRMContextDb>()
            .UseSqlServer("Server=unused;Database=model_only").Options);
}
