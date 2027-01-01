using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010006_AddCheckoutIdempotency")]
public sealed class AddCheckoutIdempotency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CheckoutIdempotencyRecords",
            schema: "commerce",
            columns: table => new
            {
                KeyHash = table.Column<byte[]>(type: "binary(32)", nullable: false),
                StudentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestFingerprint = table.Column<byte[]>(type: "binary(32)", nullable: false),
                PurchaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CheckoutIdempotencyRecords", x => x.KeyHash);
                table.CheckConstraint(
                    "CK_CheckoutIdempotencyRecords_HashLengths",
                    "DATALENGTH([KeyHash]) = 32 AND DATALENGTH([RequestFingerprint]) = 32");
                table.CheckConstraint(
                    "CK_CheckoutIdempotencyRecords_Expiry",
                    "[ExpiresAt] > [CreatedAt]");
                table.ForeignKey(
                    "FK_CheckoutIdempotencyRecords_StudentAccounts_StudentAccountId",
                    x => x.StudentAccountId,
                    principalSchema: "identity",
                    principalTable: "StudentAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    "FK_CheckoutIdempotencyRecords_Courses_CourseId",
                    x => x.CourseId,
                    principalSchema: "content",
                    principalTable: "Courses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    "FK_CheckoutIdempotencyRecords_CoursePurchases_PurchaseId",
                    x => x.PurchaseId,
                    principalSchema: "commerce",
                    principalTable: "CoursePurchases",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CheckoutIdempotencyRecords_PurchaseId",
            schema: "commerce",
            table: "CheckoutIdempotencyRecords",
            column: "PurchaseId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CheckoutIdempotencyRecords_Student_Course_Expiry",
            schema: "commerce",
            table: "CheckoutIdempotencyRecords",
            columns: new[] { "StudentAccountId", "CourseId", "ExpiresAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CheckoutIdempotencyRecords",
            schema: "commerce");
    }
}
