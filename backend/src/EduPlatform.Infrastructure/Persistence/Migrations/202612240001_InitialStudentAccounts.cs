using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612240001_InitialStudentAccounts")]
public sealed class InitialStudentAccounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "identity");

        migrationBuilder.CreateTable(
            name: "StudentAccounts",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PhoneNumberE164 = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_StudentAccounts", x => x.Id));

        migrationBuilder.CreateIndex(
            name: "IX_StudentAccounts_PhoneNumberE164",
            schema: "identity",
            table: "StudentAccounts",
            column: "PhoneNumberE164",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "StudentAccounts", schema: "identity");
    }
}
