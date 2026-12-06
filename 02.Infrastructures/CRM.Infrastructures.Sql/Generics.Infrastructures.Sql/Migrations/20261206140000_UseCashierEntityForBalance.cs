using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CRM.Infrastructures.Sql.Migrations.CRMContextDbMigrations;

public partial class UseCashierEntityForBalance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Resolve ownership from the actual source record, never by guessing from UserId.
        // Include soft-deleted history. Stop on missing or ambiguous source data.
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1 FROM dbo.Accountancies a
                LEFT JOIN dbo.Cashes c ON c.Id = a.CashId
                LEFT JOIN dbo.RequestAmounts r ON r.Id = a.RequestAmountId
                LEFT JOIN dbo.Cashiers k ON k.Id = CASE WHEN a.CashId IS NOT NULL THEN c.CashierId ELSE r.TargetPersonId END
                WHERE (a.InvoiceType = 4 OR a.CashierId IS NOT NULL)
                AND (
                    a.InvoiceType <> 4 OR k.Id IS NULL
                    OR (a.CashId IS NULL AND (a.RequestAmountId IS NULL OR r.RequestAmountType <> 3 OR r.Id IS NULL OR a.AccType <> 1))
                    OR (a.CashId IS NOT NULL AND (a.RequestAmountId IS NOT NULL OR c.Id IS NULL OR a.AccType <> 0))
                )
            )
                THROW 51000, 'Cashier migration blocked: unresolved or ambiguous source ownership in Accountancies.', 1;

            DECLARE @count bigint, @credit decimal(38,0), @debit decimal(38,0);
            SELECT @count = COUNT_BIG(*), @credit = COALESCE(SUM(credit),0), @debit = COALESCE(SUM(debit),0)
            FROM dbo.Accountancies WHERE InvoiceType = 4;

            UPDATE a SET CashierId = c.CashierId
            FROM dbo.Accountancies a INNER JOIN dbo.Cashes c ON c.Id = a.CashId
            WHERE a.InvoiceType = 4;

            UPDATE a SET CashierId = r.TargetPersonId
            FROM dbo.Accountancies a INNER JOIN dbo.RequestAmounts r ON r.Id = a.RequestAmountId
            WHERE a.InvoiceType = 4;

            IF EXISTS (
                SELECT 1 FROM (
                    SELECT COUNT_BIG(*) AS N, COALESCE(SUM(credit),0) AS C, COALESCE(SUM(debit),0) AS D
                    FROM dbo.Accountancies WHERE InvoiceType = 4
                ) actual WHERE actual.N <> @count OR actual.C <> @credit OR actual.D <> @debit
            )
                THROW 51000, 'Cashier migration blocked: financial totals changed.', 1;
            """);
        migrationBuilder.AddColumn<bool>(name: "PreventCashierOverdraft", table: "ASettings", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.CreateIndex(name: "IX_Accountancies_CashierId", table: "Accountancies", column: "CashierId");
        migrationBuilder.AddForeignKey(name: "FK_Accountancies_Cashiers_CashierId", table: "Accountancies",
            column: "CashierId", principalTable: "Cashiers", principalColumn: "Id", onDelete: ReferentialAction.NoAction);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // A rollback cannot reconstruct historically misassigned UserIds safely.
        // Restore from the pre-migration backup instead of silently merging independent balances.
        migrationBuilder.Sql("THROW 51000, 'Cashier ownership migration is not safely reversible. Restore the pre-migration backup.', 1;");
    }
}
