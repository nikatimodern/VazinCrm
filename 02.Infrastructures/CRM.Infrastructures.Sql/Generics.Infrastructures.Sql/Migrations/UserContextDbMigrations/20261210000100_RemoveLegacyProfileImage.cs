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
        // Disk files and PersonImageUrl are independent of this redundant column.
        migrationBuilder.DropColumn(name: "PersonImage", table: "AspNetUsers");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(name: "PersonImage", table: "AspNetUsers",
            type: "varbinary(max)", nullable: true);
    }
}
