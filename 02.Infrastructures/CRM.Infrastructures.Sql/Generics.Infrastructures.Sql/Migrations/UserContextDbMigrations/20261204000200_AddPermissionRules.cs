using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CRM.Infrastructures.Sql.Migrations.UserContextDbMigrations;

[DbContext(typeof(UserContextDb))]
[Migration("20261204000200_AddPermissionRules")]
public sealed class AddPermissionRules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("RuleSettings", "AccessPermissions", "nvarchar(4000)", maxLength: 4000, nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE RuleSettings IS NOT NULL)
                THROW 51000, 'Remove configured permission rules before downgrading.', 1;
            """);
        migrationBuilder.DropColumn("RuleSettings", "AccessPermissions");
    }
}
