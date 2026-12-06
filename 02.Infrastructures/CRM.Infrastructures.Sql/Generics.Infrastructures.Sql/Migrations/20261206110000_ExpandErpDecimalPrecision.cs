using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CRM.Infrastructures.Sql.Migrations.CRMContextDbMigrations;

public partial class ExpandErpDecimalPrecision : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Preserve the full previous integer range; no values are rewritten or backfilled.
        migrationBuilder.DropCheckConstraint(
            name: "CK_SupplyFactorItemAllocations_Weight", table: "SupplyFactorItemAllocations");
        migrationBuilder.AlterColumn<decimal>(
            name: "BackWard", table: "Accountancies", type: "decimal(20,4)",
            precision: 20, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(18,2)",
            oldPrecision: 18, oldScale: 2, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "credit", table: "Accountancies", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "debit", table: "Accountancies", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "discount", table: "Accountancies", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "tax", table: "Accountancies", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Cashes", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Fee", table: "Cashes", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Checks", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "Factors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "PaymentAmount", table: "Factors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "ReciveAmount", table: "Factors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmount", table: "Factors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmountTax", table: "Factors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalTax", table: "Factors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "FactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminTotalAmount", table: "FactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminUnitAmount", table: "FactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaxAmount", table: "FactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "FactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "FactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Payments", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "PreFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "PaymentAmount", table: "PreFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "ReciveAmount", table: "PreFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmount", table: "PreFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmountTax", table: "PreFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalTax", table: "PreFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "PreFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminTotalAmount", table: "PreFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminUnitAmount", table: "PreFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaxAmount", table: "PreFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "PreFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "PreFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "NonRasmiAmount", table: "ProductAmounts", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "RasmiAmount", table: "ProductAmounts", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "AcceptedAmount", table: "RequestAmounts", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "RequestAmounts", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "RequestAmountPayments", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "Supplies", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "Supplies", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "SupplyFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "PaymentAmount", table: "SupplyFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmount", table: "SupplyFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalTax", table: "SupplyFactors", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "SupplyFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaxAmount", table: "SupplyFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "SupplyFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "SupplyFactorItems", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "WeightCount", table: "SupplyFactorItems", type: "decimal(20,4)",
            precision: 20, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(18,2)",
            oldPrecision: 18, oldScale: 2);

        migrationBuilder.AlterColumn<decimal>(
            name: "Weight", table: "SupplyFactorItemAllocations", type: "decimal(20,4)",
            precision: 20, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(18,2)",
            oldPrecision: 18, oldScale: 2);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Transfers", type: "decimal(24,4)",
            precision: 24, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,0)",
            oldPrecision: 20, oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "Weight", table: "WarehouseProductVouchers", type: "decimal(22,4)",
            precision: 22, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,2)",
            oldPrecision: 20, oldScale: 2);

        migrationBuilder.AlterColumn<decimal>(
            name: "Weight", table: "WarehouseTransactions", type: "decimal(22,4)",
            precision: 22, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,2)",
            oldPrecision: 20, oldScale: 2);
        migrationBuilder.AddCheckConstraint(
            name: "CK_SupplyFactorItemAllocations_Weight", table: "SupplyFactorItemAllocations", sql: "[Weight] > 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Refuse to round any data entered with the expanded precision.
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [dbo].[Accountancies] WHERE [BackWard] <> ROUND([BackWard], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in Accountancies.BackWard.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Accountancies] WHERE [credit] <> ROUND([credit], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Accountancies.credit.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Accountancies] WHERE [debit] <> ROUND([debit], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Accountancies.debit.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Accountancies] WHERE [discount] <> ROUND([discount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Accountancies.discount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Accountancies] WHERE [tax] <> ROUND([tax], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Accountancies.tax.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Cashes] WHERE [Amount] <> ROUND([Amount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Cashes.Amount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Cashes] WHERE [Fee] <> ROUND([Fee], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Cashes.Fee.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Checks] WHERE [Amount] <> ROUND([Amount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Checks.Amount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Factors] WHERE [Discount] <> ROUND([Discount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Factors.Discount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Factors] WHERE [PaymentAmount] <> ROUND([PaymentAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Factors.PaymentAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Factors] WHERE [ReciveAmount] <> ROUND([ReciveAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Factors.ReciveAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Factors] WHERE [SumTotalAmount] <> ROUND([SumTotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Factors.SumTotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Factors] WHERE [SumTotalAmountTax] <> ROUND([SumTotalAmountTax], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Factors.SumTotalAmountTax.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Factors] WHERE [TotalTax] <> ROUND([TotalTax], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Factors.TotalTax.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[FactorItems] WHERE [Discount] <> ROUND([Discount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in FactorItems.Discount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[FactorItems] WHERE [TaminTotalAmount] <> ROUND([TaminTotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in FactorItems.TaminTotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[FactorItems] WHERE [TaminUnitAmount] <> ROUND([TaminUnitAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in FactorItems.TaminUnitAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[FactorItems] WHERE [TaxAmount] <> ROUND([TaxAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in FactorItems.TaxAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[FactorItems] WHERE [TotalAmount] <> ROUND([TotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in FactorItems.TotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[FactorItems] WHERE [UnitAmount] <> ROUND([UnitAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in FactorItems.UnitAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Payments] WHERE [Amount] <> ROUND([Amount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Payments.Amount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactors] WHERE [Discount] <> ROUND([Discount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactors.Discount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactors] WHERE [PaymentAmount] <> ROUND([PaymentAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactors.PaymentAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactors] WHERE [ReciveAmount] <> ROUND([ReciveAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactors.ReciveAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactors] WHERE [SumTotalAmount] <> ROUND([SumTotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactors.SumTotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactors] WHERE [SumTotalAmountTax] <> ROUND([SumTotalAmountTax], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactors.SumTotalAmountTax.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactors] WHERE [TotalTax] <> ROUND([TotalTax], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactors.TotalTax.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactorItems] WHERE [Discount] <> ROUND([Discount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactorItems.Discount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactorItems] WHERE [TaminTotalAmount] <> ROUND([TaminTotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactorItems.TaminTotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactorItems] WHERE [TaminUnitAmount] <> ROUND([TaminUnitAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactorItems.TaminUnitAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactorItems] WHERE [TaxAmount] <> ROUND([TaxAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactorItems.TaxAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactorItems] WHERE [TotalAmount] <> ROUND([TotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactorItems.TotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[PreFactorItems] WHERE [UnitAmount] <> ROUND([UnitAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in PreFactorItems.UnitAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[ProductAmounts] WHERE [NonRasmiAmount] <> ROUND([NonRasmiAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in ProductAmounts.NonRasmiAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[ProductAmounts] WHERE [RasmiAmount] <> ROUND([RasmiAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in ProductAmounts.RasmiAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[RequestAmounts] WHERE [AcceptedAmount] <> ROUND([AcceptedAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in RequestAmounts.AcceptedAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[RequestAmounts] WHERE [Amount] <> ROUND([Amount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in RequestAmounts.Amount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[RequestAmountPayments] WHERE [Amount] <> ROUND([Amount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in RequestAmountPayments.Amount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Supplies] WHERE [TotalAmount] <> ROUND([TotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Supplies.TotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Supplies] WHERE [UnitAmount] <> ROUND([UnitAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Supplies.UnitAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactors] WHERE [Discount] <> ROUND([Discount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactors.Discount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactors] WHERE [PaymentAmount] <> ROUND([PaymentAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactors.PaymentAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactors] WHERE [SumTotalAmount] <> ROUND([SumTotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactors.SumTotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactors] WHERE [TotalTax] <> ROUND([TotalTax], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactors.TotalTax.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItems] WHERE [Discount] <> ROUND([Discount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItems.Discount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItems] WHERE [TaxAmount] <> ROUND([TaxAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItems.TaxAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItems] WHERE [TotalAmount] <> ROUND([TotalAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItems.TotalAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItems] WHERE [UnitAmount] <> ROUND([UnitAmount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItems.UnitAmount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItems] WHERE [WeightCount] <> ROUND([WeightCount], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItems.WeightCount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItemAllocations] WHERE [Weight] <> ROUND([Weight], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItemAllocations.Weight.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[Transfers] WHERE [Amount] <> ROUND([Amount], 0, 1))
                THROW 51000, 'Rollback would lose fractional data in Transfers.Amount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[WarehouseProductVouchers] WHERE [Weight] <> ROUND([Weight], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in WarehouseProductVouchers.Weight.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[WarehouseTransactions] WHERE [Weight] <> ROUND([Weight], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in WarehouseTransactions.Weight.', 1;
            """);
        migrationBuilder.DropCheckConstraint(
            name: "CK_SupplyFactorItemAllocations_Weight", table: "SupplyFactorItemAllocations");
        migrationBuilder.AlterColumn<decimal>(
            name: "BackWard", table: "Accountancies", type: "decimal(18,2)",
            precision: 18, scale: 2, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(20,4)",
            oldPrecision: 20, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "credit", table: "Accountancies", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "debit", table: "Accountancies", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "discount", table: "Accountancies", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "tax", table: "Accountancies", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Cashes", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Fee", table: "Cashes", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Checks", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "Factors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "PaymentAmount", table: "Factors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "ReciveAmount", table: "Factors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmount", table: "Factors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmountTax", table: "Factors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalTax", table: "Factors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "FactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminTotalAmount", table: "FactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminUnitAmount", table: "FactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaxAmount", table: "FactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "FactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "FactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Payments", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "PreFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "PaymentAmount", table: "PreFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "ReciveAmount", table: "PreFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmount", table: "PreFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmountTax", table: "PreFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalTax", table: "PreFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "PreFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminTotalAmount", table: "PreFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaminUnitAmount", table: "PreFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaxAmount", table: "PreFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "PreFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "PreFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "NonRasmiAmount", table: "ProductAmounts", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "RasmiAmount", table: "ProductAmounts", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "AcceptedAmount", table: "RequestAmounts", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "RequestAmounts", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "RequestAmountPayments", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "Supplies", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "Supplies", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: true,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4, oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "SupplyFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "PaymentAmount", table: "SupplyFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "SumTotalAmount", table: "SupplyFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalTax", table: "SupplyFactors", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Discount", table: "SupplyFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TaxAmount", table: "SupplyFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "TotalAmount", table: "SupplyFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitAmount", table: "SupplyFactorItems", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "WeightCount", table: "SupplyFactorItems", type: "decimal(18,2)",
            precision: 18, scale: 2, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,4)",
            oldPrecision: 20, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Weight", table: "SupplyFactorItemAllocations", type: "decimal(18,2)",
            precision: 18, scale: 2, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(20,4)",
            oldPrecision: 20, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Amount", table: "Transfers", type: "decimal(20,0)",
            precision: 20, scale: 0, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(24,4)",
            oldPrecision: 24, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Weight", table: "WarehouseProductVouchers", type: "decimal(20,2)",
            precision: 20, scale: 2, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(22,4)",
            oldPrecision: 22, oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "Weight", table: "WarehouseTransactions", type: "decimal(20,2)",
            precision: 20, scale: 2, nullable: false,
            oldClrType: typeof(decimal), oldType: "decimal(22,4)",
            oldPrecision: 22, oldScale: 4);
        migrationBuilder.AddCheckConstraint(
            name: "CK_SupplyFactorItemAllocations_Weight", table: "SupplyFactorItemAllocations", sql: "[Weight] > 0");
    }
}
