using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CRM.Infrastructures.Sql.Migrations.UserContextDbMigrations;

[DbContext(typeof(UserContextDb))]
[Migration("20261204000100_AddAssignmentConditions")]
public sealed class AddAssignmentConditions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("ConditionSettings", "AccessRolePermissions", "nvarchar(4000)", maxLength: 4000, nullable: true);
        migrationBuilder.AddColumn<string>("ConditionSettings", "AccessUserPermissions", "nvarchar(4000)", maxLength: 4000, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.AccessRolePermissions WHERE ConditionSettings IS NOT NULL)
                OR EXISTS (SELECT 1 FROM dbo.AccessUserPermissions WHERE ConditionSettings IS NOT NULL)
                THROW 51000, 'Remove or revoke configured assignments before downgrading permission conditions.', 1;
            """);
        migrationBuilder.DropColumn("ConditionSettings", "AccessRolePermissions");
        migrationBuilder.DropColumn("ConditionSettings", "AccessUserPermissions");
    }
}
