using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612270001_AddAdminRbacRevocationAttribution")]
public sealed class AddAdminRbacRevocationAttribution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "RevokedByAdminAccountId", schema: "identity", table: "AdminAccountRoles",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "RevocationReason", schema: "identity", table: "AdminAccountRoles",
            type: "nvarchar(300)", maxLength: 300, nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "RevokedByAdminAccountId", schema: "identity", table: "AdminRolePermissions",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "RevocationReason", schema: "identity", table: "AdminRolePermissions",
            type: "nvarchar(300)", maxLength: 300, nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_AdminAccountRoles_RevokedByAdminAccountId",
            schema: "identity", table: "AdminAccountRoles", column: "RevokedByAdminAccountId");
        migrationBuilder.CreateIndex(
            name: "IX_AdminRolePermissions_RevokedByAdminAccountId",
            schema: "identity", table: "AdminRolePermissions", column: "RevokedByAdminAccountId");

        migrationBuilder.AddForeignKey(
            name: "FK_AdminAccountRoles_AdminAccounts_RevokedByAdminAccountId",
            schema: "identity", table: "AdminAccountRoles", column: "RevokedByAdminAccountId",
            principalSchema: "identity", principalTable: "AdminAccounts", principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_AdminRolePermissions_AdminAccounts_RevokedByAdminAccountId",
            schema: "identity", table: "AdminRolePermissions", column: "RevokedByAdminAccountId",
            principalSchema: "identity", principalTable: "AdminAccounts", principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AdminAccountRoles_AdminAccounts_RevokedByAdminAccountId",
            schema: "identity", table: "AdminAccountRoles");
        migrationBuilder.DropForeignKey(
            name: "FK_AdminRolePermissions_AdminAccounts_RevokedByAdminAccountId",
            schema: "identity", table: "AdminRolePermissions");
        migrationBuilder.DropIndex(
            name: "IX_AdminAccountRoles_RevokedByAdminAccountId", schema: "identity", table: "AdminAccountRoles");
        migrationBuilder.DropIndex(
            name: "IX_AdminRolePermissions_RevokedByAdminAccountId", schema: "identity", table: "AdminRolePermissions");
        migrationBuilder.DropColumn(name: "RevokedByAdminAccountId", schema: "identity", table: "AdminAccountRoles");
        migrationBuilder.DropColumn(name: "RevocationReason", schema: "identity", table: "AdminAccountRoles");
        migrationBuilder.DropColumn(name: "RevokedByAdminAccountId", schema: "identity", table: "AdminRolePermissions");
        migrationBuilder.DropColumn(name: "RevocationReason", schema: "identity", table: "AdminRolePermissions");
    }
}
