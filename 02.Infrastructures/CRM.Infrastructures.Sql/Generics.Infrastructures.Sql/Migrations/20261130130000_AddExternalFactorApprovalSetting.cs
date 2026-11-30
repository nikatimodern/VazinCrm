using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace CRM.Infrastructures.Sql.Migrations.CRMContextDbMigrations;

[DbContext(typeof(CRMContextDb))]
[Migration("20261130130000_AddExternalFactorApprovalSetting")]
public partial class AddExternalFactorApprovalSetting : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.ASettings', N'EnforceExternalFactorApproval') IS NULL
                ALTER TABLE [dbo].[ASettings] ADD [EnforceExternalFactorApproval] bit NOT NULL CONSTRAINT [DF_ASettings_EnforceExternalFactorApproval] DEFAULT (0);
            ELSE IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ASettings') AND name = N'EnforceExternalFactorApproval' AND system_type_id = TYPE_ID(N'bit') AND is_nullable = 0)
                THROW 50001, 'Existing EnforceExternalFactorApproval has an incompatible definition.', 1;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "EnforceExternalFactorApproval", table: "ASettings");
}
