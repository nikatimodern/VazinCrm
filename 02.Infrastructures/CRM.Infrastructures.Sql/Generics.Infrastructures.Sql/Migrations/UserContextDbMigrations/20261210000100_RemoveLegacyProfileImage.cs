using Generics.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CRM.Infrastructures.Sql.Migrations.UserContextDbMigrations;

[DbContext(typeof(UserContextDb))]
[Migration("20261210000100_RemoveLegacyProfileImage")]
public sealed class RemoveLegacyProfileImage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Preserve all legacy image bytes until the offline migration has successfully
        // written and verified the files and cleared the old binary column.
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.AspNetUsers WHERE PersonImage IS NOT NULL)
                THROW 51000, 'Run the offline profile image migration before removing PersonImage.', 1;
            """);

        migrationBuilder.DropColumn(name: "PersonImage", table: "AspNetUsers");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(name: "PersonImage", table: "AspNetUsers",
            type: "varbinary(max)", nullable: true);
    }
}
