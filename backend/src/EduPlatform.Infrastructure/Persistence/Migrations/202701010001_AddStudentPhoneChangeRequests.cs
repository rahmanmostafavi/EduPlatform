using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010001_AddStudentPhoneChangeRequests")]
public sealed class AddStudentPhoneChangeRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StudentPhoneChangeRequests",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CurrentPhoneNumberE164 = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false),
                NewPhoneNumberE164 = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false),
                InitiatingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DeviceLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ResolvedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudentPhoneChangeRequests", x => x.Id);
                table.CheckConstraint(
                    "CK_StudentPhoneChangeRequests_Status",
                    "[Status] IN (1, 2, 3, 4, 5)");
                table.CheckConstraint(
                    "CK_StudentPhoneChangeRequests_Expiry",
                    "[ExpiresAt] > [RequestedAt]");
                table.CheckConstraint(
                    "CK_StudentPhoneChangeRequests_PhoneNumbers",
                    "[CurrentPhoneNumberE164] <> [NewPhoneNumberE164]");
                table.ForeignKey(
                    name: "FK_StudentPhoneChangeRequests_StudentAccounts",
                    column: x => x.StudentAccountId,
                    principalSchema: "identity",
                    principalTable: "StudentAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "UX_StudentPhoneChangeRequests_OnePendingPerAccount",
            schema: "identity",
            table: "StudentPhoneChangeRequests",
            column: "StudentAccountId",
            unique: true,
            filter: "[Status] = 1");

        migrationBuilder.CreateIndex(
            name: "UX_StudentPhoneChangeRequests_OnePendingPerNewPhone",
            schema: "identity",
            table: "StudentPhoneChangeRequests",
            column: "NewPhoneNumberE164",
            unique: true,
            filter: "[Status] = 1");

        migrationBuilder.CreateIndex(
            name: "IX_StudentPhoneChangeRequests_StudentAccountId_RequestedAt",
            schema: "identity",
            table: "StudentPhoneChangeRequests",
            columns: new[] { "StudentAccountId", "RequestedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_StudentPhoneChangeRequests_Status_ExpiresAt",
            schema: "identity",
            table: "StudentPhoneChangeRequests",
            columns: new[] { "Status", "ExpiresAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "StudentPhoneChangeRequests",
            schema: "identity");
    }
}
