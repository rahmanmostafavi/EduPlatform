using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612300002_InitialOtpChallenges")]
public sealed class InitialOtpChallenges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OtpChallenges",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PhoneNumberE164 = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false),
                Purpose = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CodeHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                NextRequestAllowedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Attempts = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OtpChallenges", x => x.Id);
                table.CheckConstraint("CK_OtpChallenges_Attempts", "[Attempts] >= 0 AND [Attempts] <= 5");
                table.CheckConstraint("CK_OtpChallenges_Timestamps", "[ExpiresAt] > [CreatedAt] AND [NextRequestAllowedAt] >= [CreatedAt]");
                table.CheckConstraint("CK_OtpChallenges_Status", "[Status] IN (0, 1, 2, 3, 4)");
            });

        migrationBuilder.CreateIndex(
            name: "IX_OtpChallenges_PhoneNumberE164_Purpose_CreatedAt",
            schema: "identity",
            table: "OtpChallenges",
            columns: new[] { "PhoneNumberE164", "Purpose", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_OtpChallenges_PhoneNumberE164_Purpose_NextRequestAllowedAt",
            schema: "identity",
            table: "OtpChallenges",
            columns: new[] { "PhoneNumberE164", "Purpose", "NextRequestAllowedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_OtpChallenges_Status_ExpiresAt",
            schema: "identity",
            table: "OtpChallenges",
            columns: new[] { "Status", "ExpiresAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "OtpChallenges", schema: "identity");
    }
}
