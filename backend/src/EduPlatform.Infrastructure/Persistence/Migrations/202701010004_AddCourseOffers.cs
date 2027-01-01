using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010004_AddCourseOffers")]
public sealed class AddCourseOffers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CourseOffers",
            schema: "commerce",
            columns: table => new
            {
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CurrencyCode = table.Column<string>(type: "char(3)", nullable: false),
                ListPriceAmount = table.Column<long>(type: "bigint", nullable: false),
                DiscountAmount = table.Column<long>(type: "bigint", nullable: false),
                TeacherRevenueShareBasisPoints = table.Column<int>(type: "int", nullable: false),
                IsAvailable = table.Column<bool>(type: "bit", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseOffers", x => x.CourseId);
                table.CheckConstraint("CK_CourseOffers_ListPrice", "[ListPriceAmount] > 0");
                table.CheckConstraint("CK_CourseOffers_Discount", "[DiscountAmount] >= 0 AND [DiscountAmount] <= [ListPriceAmount]");
                table.CheckConstraint("CK_CourseOffers_TeacherShare", "[TeacherRevenueShareBasisPoints] BETWEEN 0 AND 10000");
                table.CheckConstraint("CK_CourseOffers_Currency", "[CurrencyCode] = 'IRR'");
                table.ForeignKey(
                    name: "FK_CourseOffers_Courses_CourseId",
                    column: x => x.CourseId,
                    principalSchema: "content",
                    principalTable: "Courses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CourseOffers_CourseVersions_CourseVersionId",
                    column: x => x.CourseVersionId,
                    principalSchema: "content",
                    principalTable: "CourseVersions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CourseOffers_CourseVersionId",
            schema: "commerce",
            table: "CourseOffers",
            column: "CourseVersionId",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "CourseOffers", schema: "commerce");
    }
}
