using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612270012_AddStructuredRbacAuditAttribution")]
public sealed class AddStructuredRbacAuditAttribution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ActorAdminAccountId", schema: "identity", table: "SecurityAuditEvents",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "ActorSessionId", schema: "identity", table: "SecurityAuditEvents",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "TargetAdminAccountId", schema: "identity", table: "SecurityAuditEvents",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "Operation", schema: "identity", table: "SecurityAuditEvents",
            type: "nvarchar(80)", maxLength: 80, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "ResourceType", schema: "identity", table: "SecurityAuditEvents",
            type: "nvarchar(80)", maxLength: 80, nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "ResourceId", schema: "identity", table: "SecurityAuditEvents",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "Reason", schema: "identity", table: "SecurityAuditEvents",
            type: "nvarchar(300)", maxLength: 300, nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "CorrelationId", schema: "identity", table: "SecurityAuditEvents",
            type: "uniqueidentifier", nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditEvents_ActorAdminAccountId_OccurredAt",
            schema: "identity", table: "SecurityAuditEvents",
            columns: new[] { "ActorAdminAccountId", "OccurredAt" });
        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditEvents_TargetAdminAccountId_OccurredAt",
            schema: "identity", table: "SecurityAuditEvents",
            columns: new[] { "TargetAdminAccountId", "OccurredAt" });
        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditEvents_CorrelationId",
            schema: "identity", table: "SecurityAuditEvents", column: "CorrelationId");

        migrationBuilder.AddForeignKey(
            name: "FK_SecurityAuditEvents_AdminAccounts_ActorAdminAccountId",
            schema: "identity", table: "SecurityAuditEvents", column: "ActorAdminAccountId",
            principalSchema: "identity", principalTable: "AdminAccounts", principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_SecurityAuditEvents_AdminAccounts_TargetAdminAccountId",
            schema: "identity", table: "SecurityAuditEvents", column: "TargetAdminAccountId",
            principalSchema: "identity", principalTable: "AdminAccounts", principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_SecurityAuditEvents_AdminSessions_ActorSessionId",
            schema: "identity", table: "SecurityAuditEvents", column: "ActorSessionId",
            principalSchema: "identity", principalTable: "AdminSessions", principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_SecurityAuditEvents_AdminAccounts_ActorAdminAccountId",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropForeignKey(
            name: "FK_SecurityAuditEvents_AdminAccounts_TargetAdminAccountId",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropForeignKey(
            name: "FK_SecurityAuditEvents_AdminSessions_ActorSessionId",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropIndex(
            name: "IX_SecurityAuditEvents_ActorAdminAccountId_OccurredAt",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropIndex(
            name: "IX_SecurityAuditEvents_TargetAdminAccountId_OccurredAt",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropIndex(
            name: "IX_SecurityAuditEvents_CorrelationId",
            schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "ActorAdminAccountId", schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "ActorSessionId", schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "TargetAdminAccountId", schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "Operation", schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "ResourceType", schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "ResourceId", schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "Reason", schema: "identity", table: "SecurityAuditEvents");
        migrationBuilder.DropColumn(name: "CorrelationId", schema: "identity", table: "SecurityAuditEvents");
    }
}
