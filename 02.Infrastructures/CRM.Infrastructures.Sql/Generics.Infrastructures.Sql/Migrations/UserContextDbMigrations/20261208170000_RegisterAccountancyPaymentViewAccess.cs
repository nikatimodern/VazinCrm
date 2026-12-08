using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CRM.Infrastructures.Sql.Migrations.UserContextDbMigrations;

[DbContext(typeof(UserContextDb))]
[Migration("20261208170000_RegisterAccountancyPaymentViewAccess")]
public sealed class RegisterAccountancyPaymentViewAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Accountancy');
        IF @Entity IS NULL THROW 51000, 'Register Accountancy first.', 1;
        IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity
            AND [Key] IN (N'ViewCash', N'ViewCheque', N'ViewCredit', N'ViewBarter')
            AND (SupportsScope = 0 OR GrantToAllAccounts = 1))
            THROW 51000, 'Incompatible accountancy View permission definition.', 1;
        INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
        SELECT NEWID(), @Entity, v.K, v.T, v.T, 1, 1, 0, SYSUTCDATETIME()
        FROM (VALUES (N'ViewCash', N'مشاهده صورتحساب نقدی'),
            (N'ViewCheque', N'مشاهده صورتحساب چکی'),
            (N'ViewCredit', N'مشاهده صورتحساب اعتباری'),
            (N'ViewBarter', N'مشاهده صورتحساب تهاتری')) v(K,T)
        WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions p WHERE p.AccessEntityId = @Entity AND p.[Key] = v.K);
        """);
    protected override void Down(MigrationBuilder migrationBuilder) { /* Preserve explicit administrator grants. */ }
}
