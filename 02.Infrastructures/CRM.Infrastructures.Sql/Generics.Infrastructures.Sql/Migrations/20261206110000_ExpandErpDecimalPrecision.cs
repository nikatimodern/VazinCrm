using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CRM.Infrastructures.Sql.Migrations.CRMContextDbMigrations;

public partial class ExpandErpDecimalPrecision : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Widen quantities only, retaining the existing integer capacity and all stored values.
        migrationBuilder.DropCheckConstraint(
            name: "CK_SupplyFactorItemAllocations_Weight", table: "SupplyFactorItemAllocations");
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
        // Do not silently discard quantities entered with four decimal places.
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItems] WHERE [WeightCount] <> ROUND([WeightCount], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItems.WeightCount.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[SupplyFactorItemAllocations] WHERE [Weight] <> ROUND([Weight], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in SupplyFactorItemAllocations.Weight.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[WarehouseProductVouchers] WHERE [Weight] <> ROUND([Weight], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in WarehouseProductVouchers.Weight.', 1;
            IF EXISTS (SELECT 1 FROM [dbo].[WarehouseTransactions] WHERE [Weight] <> ROUND([Weight], 2, 1))
                THROW 51000, 'Rollback would lose fractional data in WarehouseTransactions.Weight.', 1;
            """);
        migrationBuilder.DropCheckConstraint(
            name: "CK_SupplyFactorItemAllocations_Weight", table: "SupplyFactorItemAllocations");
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
