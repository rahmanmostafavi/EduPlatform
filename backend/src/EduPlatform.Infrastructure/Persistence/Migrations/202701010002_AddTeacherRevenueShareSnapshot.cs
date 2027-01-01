using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010002_AddTeacherRevenueShareSnapshot")]
public sealed class AddTeacherRevenueShareSnapshot : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "TeacherRevenueShareBasisPoints",
            schema: "commerce",
            table: "CoursePurchases",
            type: "int",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_CoursePurchases_TeacherRevenueShare",
            schema: "commerce",
            table: "CoursePurchases",
            sql: "[TeacherRevenueShareBasisPoints] IS NULL OR [TeacherRevenueShareBasisPoints] BETWEEN 0 AND 10000");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_CoursePurchases_TeacherRevenueShare",
            schema: "commerce",
            table: "CoursePurchases");

        migrationBuilder.DropColumn(
            name: "TeacherRevenueShareBasisPoints",
            schema: "commerce",
            table: "CoursePurchases");
    }
}
