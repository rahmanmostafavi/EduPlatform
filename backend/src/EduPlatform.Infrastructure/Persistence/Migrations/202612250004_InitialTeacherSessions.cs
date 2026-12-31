using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250004_InitialTeacherSessions")]
public sealed class InitialTeacherSessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TeacherSessions",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeacherAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenFamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RefreshTokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                LastActivityAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RefreshTokenExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                DeviceLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TeacherSessions", x => x.Id);
                table.ForeignKey(
                    name: "FK_TeacherSessions_TeacherAccounts_TeacherAccountId",
                    column: x => x.TeacherAccountId,
                    principalSchema: "identity",
                    principalTable: "TeacherAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TeacherSessions_RefreshTokenHash",
            schema: "identity",
            table: "TeacherSessions",
            column: "RefreshTokenHash",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_TeacherSessions_TeacherAccountId_RevokedAt_LastActivityAt",
            schema: "identity",
            table: "TeacherSessions",
            columns: new[] { "TeacherAccountId", "RevokedAt", "LastActivityAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "TeacherSessions", schema: "identity");
    }
}
