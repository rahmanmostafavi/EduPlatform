using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250005_InitialConsumedTeacherRefreshTokens")]
public sealed class InitialConsumedTeacherRefreshTokens : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ConsumedTeacherRefreshTokens",
            schema: "identity",
            columns: table => new
            {
                TokenHash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: false),
                SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenFamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeacherAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ConsumedTeacherRefreshTokens", x => x.TokenHash));

        migrationBuilder.CreateIndex(
            name: "IX_ConsumedTeacherRefreshTokens_TokenFamilyId",
            schema: "identity", table: "ConsumedTeacherRefreshTokens", column: "TokenFamilyId");
        migrationBuilder.CreateIndex(
            name: "IX_ConsumedTeacherRefreshTokens_ExpiresAt",
            schema: "identity", table: "ConsumedTeacherRefreshTokens", column: "ExpiresAt");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "ConsumedTeacherRefreshTokens", schema: "identity");
}
