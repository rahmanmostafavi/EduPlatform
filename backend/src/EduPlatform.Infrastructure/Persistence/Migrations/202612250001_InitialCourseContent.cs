using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250001_InitialCourseContent")]
public sealed class InitialCourseContent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("content");
        migrationBuilder.CreateTable(
            name: "Courses", schema: "content",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OwnerTeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SubjectCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                GradeLevel = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CurrentPublishedVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                IsArchived = table.Column<bool>(type: "bit", nullable: false),
                ArchivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Courses", x => x.Id));

        migrationBuilder.CreateTable(
            name: "CourseVersions", schema: "content",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VersionNumber = table.Column<int>(type: "int", nullable: false),
                SubjectCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                GradeLevel = table.Column<int>(type: "int", nullable: false),
                Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Description = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ReviewerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ReviewFeedback = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseVersions", x => x.Id);
                table.ForeignKey(
                    name: "FK_CourseVersions_Courses_CourseId",
                    column: x => x.CourseId,
                    principalSchema: "content",
                    principalTable: "Courses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseSections", schema: "content",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseSections", x => x.Id);
                table.ForeignKey(
                    name: "FK_CourseSections_CourseVersions_CourseVersionId",
                    column: x => x.CourseVersionId,
                    principalSchema: "content",
                    principalTable: "CourseVersions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseLessons", schema: "content",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseSectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                ContentKind = table.Column<int>(type: "int", nullable: false),
                TextContent = table.Column<string>(type: "nvarchar(max)", nullable: true),
                AssetReference = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseLessons", x => x.Id);
                table.ForeignKey(
                    name: "FK_CourseLessons_CourseSections_CourseSectionId",
                    column: x => x.CourseSectionId,
                    principalSchema: "content",
                    principalTable: "CourseSections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Courses_IsArchived_GradeLevel_SubjectCode",
            schema: "content", table: "Courses",
            columns: new[] { "IsArchived", "GradeLevel", "SubjectCode" });
        migrationBuilder.CreateIndex(
            name: "IX_CourseVersions_CourseId_VersionNumber",
            schema: "content", table: "CourseVersions",
            columns: new[] { "CourseId", "VersionNumber" }, unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_CourseVersions_CourseId_Status",
            schema: "content", table: "CourseVersions",
            columns: new[] { "CourseId", "Status" });
        migrationBuilder.CreateIndex(
            name: "IX_CourseSections_CourseVersionId_SortOrder",
            schema: "content", table: "CourseSections",
            columns: new[] { "CourseVersionId", "SortOrder" }, unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_CourseLessons_CourseSectionId_SortOrder",
            schema: "content", table: "CourseLessons",
            columns: new[] { "CourseSectionId", "SortOrder" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("CourseLessons", "content");
        migrationBuilder.DropTable("CourseSections", "content");
        migrationBuilder.DropTable("CourseVersions", "content");
        migrationBuilder.DropTable("Courses", "content");
    }
}
