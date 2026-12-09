using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CRM.Infrastructures.Sql.Migrations
{
    /// <inheritdoc />
    public partial class AddShowToCustomerToBankAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ShowToCustomer",
                table: "BankAccounts",
                type: "bit",
                nullable: false,
                defaultValue: false);
            
            migrationBuilder.Sql(@"
                UPDATE [BankAccounts]
                SET [ShowToCustomer] = [Active]
                WHERE [BankAccountType] = 1
                  AND [IsDeleted] = 0;
            ");

                        migrationBuilder.Sql(@"
                UPDATE [BankAccounts]
                SET [Active] = 1
                WHERE [IsDeleted] = 0;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ShowToCustomer",
                table: "BankAccounts");
        }
    }
}
