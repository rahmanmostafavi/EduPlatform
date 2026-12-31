using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250003_InitialTeacherAccounts")]
public sealed class InitialTeacherAccounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TeacherAccounts",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PhoneNumberE164 = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TeacherAccounts", x => x.Id);
                table.ForeignKey(
                    name: "FK_TeacherAccounts_TeacherProfiles_Id",
                    column: x => x.Id,
                    principalSchema: "identity",
                    principalTable: "TeacherProfiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TeacherAccounts_PhoneNumberE164",
            schema: "identity",
            table: "TeacherAccounts",
            column: "PhoneNumberE164",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "TeacherAccounts", schema: "identity");
    }
}
