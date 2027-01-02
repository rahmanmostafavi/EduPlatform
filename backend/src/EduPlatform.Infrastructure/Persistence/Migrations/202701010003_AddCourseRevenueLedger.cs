using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010003_AddCourseRevenueLedger")]
public sealed class AddCourseRevenueLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CourseRevenueLedgerTransactions",
            schema: "commerce",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CoursePurchaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SourceReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                CurrencyCode = table.Column<string>(type: "char(3)", nullable: false),
                GrossAmount = table.Column<long>(type: "bigint", nullable: false),
                GatewayFeeAmount = table.Column<long>(type: "bigint", nullable: false),
                NetAmount = table.Column<long>(type: "bigint", nullable: false),
                PostedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseRevenueLedgerTransactions", x => x.Id);
                table.CheckConstraint("CK_CourseRevenueLedgerTransactions_Amounts",
                    "[GrossAmount] >= 0 AND [GatewayFeeAmount] >= 0 AND [GatewayFeeAmount] <= [GrossAmount] AND [NetAmount] = [GrossAmount] - [GatewayFeeAmount]");
                table.ForeignKey(
                    name: "FK_CourseRevenueLedgerTransactions_CoursePurchases_CoursePurchaseId",
                    column: x => x.CoursePurchaseId,
                    principalSchema: "commerce",
                    principalTable: "CoursePurchases",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseRevenueLedgerLines",
            schema: "commerce",
            columns: table => new
            {
                TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LineNumber = table.Column<int>(type: "int", nullable: false),
                AccountCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Direction = table.Column<int>(type: "int", nullable: false),
                Amount = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseRevenueLedgerLines", x => new { x.TransactionId, x.LineNumber });
                table.CheckConstraint("CK_CourseRevenueLedgerLines_LineNumber", "[LineNumber] > 0");
                table.CheckConstraint("CK_CourseRevenueLedgerLines_Amount", "[Amount] >= 0");
                table.CheckConstraint("CK_CourseRevenueLedgerLines_Direction", "[Direction] IN (1, 2)");
                table.ForeignKey(
                    name: "FK_CourseRevenueLedgerLines_CourseRevenueLedgerTransactions_TransactionId",
                    column: x => x.TransactionId,
                    principalSchema: "commerce",
                    principalTable: "CourseRevenueLedgerTransactions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CourseRevenueLedgerTransactions_CoursePurchaseId",
            schema: "commerce",
            table: "CourseRevenueLedgerTransactions",
            column: "CoursePurchaseId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_CourseRevenueLedgerTransactions_SourceReference",
            schema: "commerce",
            table: "CourseRevenueLedgerTransactions",
            column: "SourceReference",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_CourseRevenueLedgerLines_TransactionId_AccountCode",
            schema: "commerce",
            table: "CourseRevenueLedgerLines",
            columns: new[] { "TransactionId", "AccountCode" },
            unique: true);

        migrationBuilder.Sql("""
            CREATE OR ALTER TRIGGER [commerce].[TR_CourseRevenueLedgerTransactions_AppendOnly]
            ON [commerce].[CourseRevenueLedgerTransactions]
            AFTER UPDATE, DELETE
            AS
            BEGIN
                SET NOCOUNT ON;
                THROW 51000, 'Course revenue ledger transactions are append-only.', 1;
            END;
            """);

        migrationBuilder.Sql("""
            CREATE OR ALTER TRIGGER [commerce].[TR_CourseRevenueLedgerLines_AppendOnly]
            ON [commerce].[CourseRevenueLedgerLines]
            AFTER UPDATE, DELETE
            AS
            BEGIN
                SET NOCOUNT ON;
                THROW 51001, 'Course revenue ledger lines are append-only.', 1;
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TRIGGER IF EXISTS [commerce].[TR_CourseRevenueLedgerLines_AppendOnly];");
        migrationBuilder.Sql("DROP TRIGGER IF EXISTS [commerce].[TR_CourseRevenueLedgerTransactions_AppendOnly];");
        migrationBuilder.DropTable(name: "CourseRevenueLedgerLines", schema: "commerce");
        migrationBuilder.DropTable(name: "CourseRevenueLedgerTransactions", schema: "commerce");
    }
}
