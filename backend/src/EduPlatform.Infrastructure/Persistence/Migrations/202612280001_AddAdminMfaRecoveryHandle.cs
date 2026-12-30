using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612280001_AddAdminMfaRecoveryHandle")]
public sealed class AddAdminMfaRecoveryHandle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "TotpReplacementRecoveryHandleHash",
            schema: "identity",
            table: "AdminAccounts",
            type: "varchar(64)",
            maxLength: 64,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "TotpReplacementRecoveryHandleHash",
            schema: "identity",
            table: "AdminAccounts");
    }
}
