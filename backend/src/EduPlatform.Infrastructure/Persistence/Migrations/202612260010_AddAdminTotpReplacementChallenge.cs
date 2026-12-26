using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612260010_AddAdminTotpReplacementChallenge")]
public sealed class AddAdminTotpReplacementChallenge : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "TotpReplacementSecretEncrypted",
            schema: "identity",
            table: "AdminAccounts",
            type: "nvarchar(512)",
            maxLength: 512,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "TotpReplacementExpiresAt",
            schema: "identity",
            table: "AdminAccounts",
            type: "datetimeoffset",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "TotpReplacementSecretEncrypted",
            schema: "identity",
            table: "AdminAccounts");

        migrationBuilder.DropColumn(
            name: "TotpReplacementExpiresAt",
            schema: "identity",
            table: "AdminAccounts");
    }
}
