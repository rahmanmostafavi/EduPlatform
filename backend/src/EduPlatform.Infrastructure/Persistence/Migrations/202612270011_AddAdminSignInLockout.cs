using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612270011_AddAdminSignInLockout")]
public sealed class AddAdminSignInLockout : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "FailedSignInAttempts",
            schema: "identity",
            table: "AdminAccounts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LockedOutUntil",
            schema: "identity",
            table: "AdminAccounts",
            type: "datetimeoffset",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "FailedSignInAttempts", schema: "identity", table: "AdminAccounts");
        migrationBuilder.DropColumn(name: "LockedOutUntil", schema: "identity", table: "AdminAccounts");
    }
}
