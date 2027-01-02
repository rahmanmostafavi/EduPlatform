using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612270013_AddStructuredRbacAuditRoleTarget")]
public sealed class AddStructuredRbacAuditRoleTarget : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "TargetRoleId", schema: "identity", table: "SecurityAuditEvents",
            type: "uniqueidentifier", nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditEvents_TargetRoleId_OccurredAt",
            schema: "identity", table: "SecurityAuditEvents",
            columns: new[] { "TargetRoleId", "OccurredAt" });

        migrationBuilder.AddForeignKey(
            name: "FK_SecurityAuditEvents_AdminRoles_TargetRoleId",
            schema: "identity", table: "SecurityAuditEvents", column: "TargetRoleId",
            principalSchema: "identity", principalTable: "AdminRoles", principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_SecurityAuditEvents_AdminRoles_TargetRoleId",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropIndex(
            name: "IX_SecurityAuditEvents_TargetRoleId_OccurredAt",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(
            name: "TargetRoleId", schema: "identity", table: "SecurityAuditEvents");
    }
}
