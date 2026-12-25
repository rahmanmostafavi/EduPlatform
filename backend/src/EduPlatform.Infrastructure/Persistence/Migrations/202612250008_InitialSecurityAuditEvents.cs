using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250008_InitialSecurityAuditEvents")]
public sealed class InitialSecurityAuditEvents : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SecurityAuditEvents",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                EventType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Outcome = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Source = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_SecurityAuditEvents", x => x.Id));

        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditEvents_AccountId_OccurredAt",
            schema: "identity",
            table: "SecurityAuditEvents",
            columns: new[] { "AccountId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditEvents_EventType_OccurredAt",
            schema: "identity",
            table: "SecurityAuditEvents",
            columns: new[] { "EventType", "OccurredAt" });

        migrationBuilder.Sql("""
            CREATE TRIGGER [identity].[TR_SecurityAuditEvents_AppendOnly]
            ON [identity].[SecurityAuditEvents]
            INSTEAD OF UPDATE, DELETE
            AS
            BEGIN
                SET NOCOUNT ON;
                THROW 51000, 'Security audit events are append-only.', 1;
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TRIGGER IF EXISTS [identity].[TR_SecurityAuditEvents_AppendOnly];");
        migrationBuilder.DropTable(name: "SecurityAuditEvents", schema: "identity");
    }
}
