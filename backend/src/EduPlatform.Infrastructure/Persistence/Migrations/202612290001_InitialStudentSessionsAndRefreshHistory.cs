using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612290001_InitialStudentSessionsAndRefreshHistory")]
public sealed class InitialStudentSessionsAndRefreshHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StudentSessions",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenFamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RefreshTokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                LastActivityAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RefreshTokenExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                DeviceLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_StudentSessions", x => x.Id));

        migrationBuilder.CreateIndex(
            name: "IX_StudentSessions_RefreshTokenHash",
            schema: "identity",
            table: "StudentSessions",
            column: "RefreshTokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StudentSessions_StudentAccountId_RevokedAt_LastActivityAt",
            schema: "identity",
            table: "StudentSessions",
            columns: new[] { "StudentAccountId", "RevokedAt", "LastActivityAt" });

        migrationBuilder.CreateTable(
            name: "ConsumedStudentRefreshTokens",
            schema: "identity",
            columns: table => new
            {
                TokenHash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: false),
                SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenFamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ConsumedStudentRefreshTokens", x => x.TokenHash));

        migrationBuilder.CreateIndex(
            name: "IX_ConsumedStudentRefreshTokens_TokenFamilyId",
            schema: "identity",
            table: "ConsumedStudentRefreshTokens",
            column: "TokenFamilyId");

        migrationBuilder.CreateIndex(
            name: "IX_ConsumedStudentRefreshTokens_ExpiresAt",
            schema: "identity",
            table: "ConsumedStudentRefreshTokens",
            column: "ExpiresAt");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ConsumedStudentRefreshTokens", schema: "identity");
        migrationBuilder.DropTable(name: "StudentSessions", schema: "identity");
    }
}
