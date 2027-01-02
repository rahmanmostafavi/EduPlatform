using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612280002_AddAdminMfaRecoveryResults")]
public sealed class AddAdminMfaRecoveryResults : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdminMfaRecoveryResults",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AdminAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HandleHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                Ciphertext = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                Nonce = table.Column<byte[]>(type: "varbinary(12)", maxLength: 12, nullable: false),
                Tag = table.Column<byte[]>(type: "varbinary(16)", maxLength: 16, nullable: false),
                KeyId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminMfaRecoveryResults", x => x.Id);
                table.ForeignKey(
                    name: "FK_AdminMfaRecoveryResults_AdminAccounts_AdminAccountId",
                    column: x => x.AdminAccountId,
                    principalSchema: "identity",
                    principalTable: "AdminAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AdminMfaRecoveryResults_HandleHash",
            schema: "identity",
            table: "AdminMfaRecoveryResults",
            column: "HandleHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AdminMfaRecoveryResults_ExpiresAt",
            schema: "identity",
            table: "AdminMfaRecoveryResults",
            column: "ExpiresAt");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "AdminMfaRecoveryResults", schema: "identity");
}
