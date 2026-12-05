using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CRM.Infrastructures.Sql.Migrations.UserContextDbMigrations;

[DbContext(typeof(UserContextDb))]
[Migration("20261205000100_RegisterPublishedReleaseNotesAccess")]
public sealed class RegisterPublishedReleaseNotesAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("GrantToAllAccounts", "AccessPermissions", "bit", nullable: false, defaultValue: false);
        migrationBuilder.Sql("""
            DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'ReleaseNote');
            IF @Entity IS NULL THROW 51000, 'Register ReleaseNote before its published-read permission.', 1;

            IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ReadPublished' AND SupportsScope = 1)
                THROW 51000, 'Existing ReleaseNote.ReadPublished has an incompatible Scope definition.', 1;

            IF NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ReadPublished')
                INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
                VALUES (NEWID(), @Entity, N'ReadPublished', N'مشاهده نسخه‌های منتشرشده', N'مشاهده نسخه‌های منتشرشده در محدوده مخاطب انتشار', 1, 0, 1, SYSUTCDATETIME());
            ELSE
                UPDATE dbo.AccessPermissions SET GrantToAllAccounts = 1
                WHERE AccessEntityId = @Entity AND [Key] = N'ReadPublished' AND SupportsScope = 0;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("THROW 51000, 'Published release access requires a reviewed downgrade and grant preservation.', 1;");
}
