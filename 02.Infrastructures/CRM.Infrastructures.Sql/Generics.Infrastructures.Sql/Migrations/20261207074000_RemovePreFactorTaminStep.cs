using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CRM.Infrastructures.Sql.Migrations.CRMContextDbMigrations
{
    public partial class RemovePreFactorTaminStep : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TaminStep",
                table: "PreFactors");

            migrationBuilder.DropColumn(
                name: "TaminStepTxt",
                table: "PreFactors");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Historical sub-stage values cannot be recovered after dropping the columns.
            migrationBuilder.AddColumn<int>(
                name: "TaminStep",
                table: "PreFactors",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TaminStepTxt",
                table: "PreFactors",
                type: "nvarchar(max)",
                nullable: true);
        }
    }
}
