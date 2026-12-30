using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250006_InitialAdminIdentity")]
public sealed class InitialAdminIdentity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdminAccounts", schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Username = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                NormalizedUsername = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                TotpSecretEncrypted = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                TotpEnabledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_AdminAccounts", x => x.Id));

        migrationBuilder.CreateTable(
            name: "AdminSessions", schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AdminAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenFamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RefreshTokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                LastActivityAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RefreshTokenExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                DeviceLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminSessions", x => x.Id);
                table.ForeignKey(
                    name: "FK_AdminSessions_AdminAccounts_AdminAccountId",
                    column: x => x.AdminAccountId,
                    principalSchema: "identity",
                    principalTable: "AdminAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AdminRecoveryCodes", schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AdminAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CodeHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminRecoveryCodes", x => x.Id);
                table.ForeignKey(
                    name: "FK_AdminRecoveryCodes_AdminAccounts_AdminAccountId",
                    column: x => x.AdminAccountId,
                    principalSchema: "identity",
                    principalTable: "AdminAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ConsumedAdminRefreshTokens", schema: "identity",
            columns: table => new
            {
                TokenHash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: false),
                SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenFamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AdminAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ConsumedAdminRefreshTokens", x => x.TokenHash));

        migrationBuilder.CreateIndex("IX_AdminAccounts_NormalizedUsername", "AdminAccounts", "NormalizedUsername", schema: "identity", unique: true);
        migrationBuilder.CreateIndex("IX_AdminSessions_RefreshTokenHash", "AdminSessions", "RefreshTokenHash", schema: "identity", unique: true);
        migrationBuilder.CreateIndex("IX_AdminSessions_AdminAccountId_RevokedAt_LastActivityAt", "AdminSessions",
            new[] { "AdminAccountId", "RevokedAt", "LastActivityAt" }, schema: "identity");
        migrationBuilder.CreateIndex("IX_AdminRecoveryCodes_CodeHash", "AdminRecoveryCodes", "CodeHash", schema: "identity", unique: true);
        migrationBuilder.CreateIndex("IX_AdminRecoveryCodes_AdminAccountId_ConsumedAt", "AdminRecoveryCodes",
            new[] { "AdminAccountId", "ConsumedAt" }, schema: "identity");
        migrationBuilder.CreateIndex("IX_ConsumedAdminRefreshTokens_TokenFamilyId", "ConsumedAdminRefreshTokens", "TokenFamilyId", schema: "identity");
        migrationBuilder.CreateIndex("IX_ConsumedAdminRefreshTokens_ExpiresAt", "ConsumedAdminRefreshTokens", "ExpiresAt", schema: "identity");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AdminRecoveryCodes", schema: "identity");
        migrationBuilder.DropTable(name: "ConsumedAdminRefreshTokens", schema: "identity");
        migrationBuilder.DropTable(name: "AdminSessions", schema: "identity");
        migrationBuilder.DropTable(name: "AdminAccounts", schema: "identity");
    }
}
