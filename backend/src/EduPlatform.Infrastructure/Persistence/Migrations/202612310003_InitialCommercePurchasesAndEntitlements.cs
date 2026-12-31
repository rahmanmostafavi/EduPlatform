using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612310003_InitialCommercePurchasesAndEntitlements")]
public sealed class InitialCommercePurchasesAndEntitlements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("commerce");

        migrationBuilder.CreateTable(
            name: "CoursePurchases",
            schema: "commerce",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseTitle = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                CourseVersionNumber = table.Column<int>(type: "int", nullable: false),
                CurrencyCode = table.Column<string>(type: "char(3)", nullable: false),
                ListPriceAmount = table.Column<long>(type: "bigint", nullable: false),
                DiscountAmount = table.Column<long>(type: "bigint", nullable: false),
                AmountDue = table.Column<long>(type: "bigint", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                PaymentProviderCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                ProviderTransactionReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                GatewayFeeAmount = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CoursePurchases", x => x.Id);
                table.ForeignKey("FK_CoursePurchases_StudentAccounts_StudentAccountId", x => x.StudentAccountId,
                    principalSchema: "identity", principalTable: "StudentAccounts", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CoursePurchases_Courses_CourseId", x => x.CourseId,
                    principalSchema: "content", principalTable: "Courses", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CoursePurchases_CourseVersions_CourseVersionId", x => x.CourseVersionId,
                    principalSchema: "content", principalTable: "CourseVersions", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseEntitlements",
            schema: "commerce",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CoursePurchaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseEntitlements", x => x.Id);
                table.ForeignKey("FK_CourseEntitlements_CoursePurchases_CoursePurchaseId", x => x.CoursePurchaseId,
                    principalSchema: "commerce", principalTable: "CoursePurchases", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CourseEntitlements_StudentAccounts_StudentAccountId", x => x.StudentAccountId,
                    principalSchema: "identity", principalTable: "StudentAccounts", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CourseEntitlements_Courses_CourseId", x => x.CourseId,
                    principalSchema: "content", principalTable: "Courses", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CourseEntitlements_CourseVersions_CourseVersionId", x => x.CourseVersionId,
                    principalSchema: "content", principalTable: "CourseVersions", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PaymentAttempts",
            schema: "commerce",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CoursePurchaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProviderCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ProviderPaymentReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                RedirectUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                InitiatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                FailedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                SucceededAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                FailureCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                NextInquiryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LastInquiryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                InquiryCount = table.Column<int>(type: "int", nullable: false),
                LastInquiryOutcome = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                LastInquiryErrorCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PaymentAttempts", x => x.Id);
                table.ForeignKey("FK_PaymentAttempts_CoursePurchases_CoursePurchaseId", x => x.CoursePurchaseId,
                    principalSchema: "commerce", principalTable: "CoursePurchases", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_CoursePurchases_StudentAccountId_CreatedAt", "CoursePurchases",
            new[] { "StudentAccountId", "CreatedAt" }, schema: "commerce");
        migrationBuilder.CreateIndex("IX_CoursePurchases_CourseId_CourseVersionId", "CoursePurchases",
            new[] { "CourseId", "CourseVersionId" }, schema: "commerce");
        migrationBuilder.CreateIndex("IX_CoursePurchases_StudentAccountId_CourseVersionId", "CoursePurchases",
            new[] { "StudentAccountId", "CourseVersionId" }, schema: "commerce", unique: true,
            filter: "[Status] IN (1, 2)");
        migrationBuilder.CreateIndex("IX_CoursePurchases_PaymentProviderCode_ProviderTransactionReference", "CoursePurchases",
            new[] { "PaymentProviderCode", "ProviderTransactionReference" }, schema: "commerce", unique: true,
            filter: "[PaymentProviderCode] IS NOT NULL AND [ProviderTransactionReference] IS NOT NULL");

        migrationBuilder.CreateIndex("IX_CourseEntitlements_CoursePurchaseId", "CourseEntitlements",
            "CoursePurchaseId", schema: "commerce", unique: true);
        migrationBuilder.CreateIndex("IX_CourseEntitlements_StudentAccountId_CourseVersionId", "CourseEntitlements",
            new[] { "StudentAccountId", "CourseVersionId" }, schema: "commerce", unique: true);
        migrationBuilder.CreateIndex("IX_CourseEntitlements_StudentAccountId_CourseId", "CourseEntitlements",
            new[] { "StudentAccountId", "CourseId" }, schema: "commerce");

        migrationBuilder.CreateIndex("IX_PaymentAttempts_ProviderCode_IdempotencyKey", "PaymentAttempts",
            new[] { "ProviderCode", "IdempotencyKey" }, schema: "commerce", unique: true);
        migrationBuilder.CreateIndex("IX_PaymentAttempts_ProviderCode_ProviderPaymentReference", "PaymentAttempts",
            new[] { "ProviderCode", "ProviderPaymentReference" }, schema: "commerce", unique: true,
            filter: "[ProviderPaymentReference] IS NOT NULL");
        migrationBuilder.CreateIndex("IX_PaymentAttempts_CoursePurchaseId_CreatedAt", "PaymentAttempts",
            new[] { "CoursePurchaseId", "CreatedAt" }, schema: "commerce");
        migrationBuilder.CreateIndex("IX_PaymentAttempts_Status_NextInquiryAt", "PaymentAttempts",
            new[] { "Status", "NextInquiryAt" }, schema: "commerce");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("PaymentAttempts", "commerce");
        migrationBuilder.DropTable("CourseEntitlements", "commerce");
        migrationBuilder.DropTable("CoursePurchases", "commerce");
    }
}