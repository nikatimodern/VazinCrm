using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CRM.Infrastructures.Sql.Migrations.UserContextDbMigrations;

[DbContext(typeof(UserContextDb))]
[Migration("20261208110000_RegisterAccountancyExcelAccess")]
public sealed class RegisterAccountancyExcelAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Accountancy');
        IF @Entity IS NULL THROW 51000, 'Register Accountancy before its Excel export permission.', 1;
        IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ExportExcel' AND (SupportsScope = 1 OR GrantToAllAccounts = 1))
            THROW 51000, 'Existing Accountancy.ExportExcel has an incompatible permission definition.', 1;
        IF NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ExportExcel')
            INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
            VALUES (NEWID(), @Entity, N'ExportExcel', N'خروجی اکسل', N'خروجی اکسل صورتحساب‌های قابل مشاهده', 1, 0, 0, SYSUTCDATETIME());
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve administrator assignments and access history.
    }
}
