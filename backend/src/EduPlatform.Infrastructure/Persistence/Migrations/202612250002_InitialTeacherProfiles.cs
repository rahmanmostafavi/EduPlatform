using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612250002_InitialTeacherProfiles")]
public sealed class InitialTeacherProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TeacherProfiles",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                Bio = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                AvatarReference = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                IsPubliclyVisible = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_TeacherProfiles", x => x.Id));

        // Preserve existing course ownership IDs without inventing public teacher identities.
        migrationBuilder.Sql("""
            INSERT INTO [identity].[TeacherProfiles]
                ([Id], [DisplayName], [Bio], [AvatarReference], [IsPubliclyVisible], [CreatedAt], [UpdatedAt])
            SELECT DISTINCT [OwnerTeacherId], NULL, NULL, NULL, 0, SYSUTCDATETIME(), SYSUTCDATETIME()
            FROM [content].[Courses];
            """);

        migrationBuilder.CreateIndex(
            name: "IX_TeacherProfiles_IsPubliclyVisible_DisplayName",
            schema: "identity",
            table: "TeacherProfiles",
            columns: new[] { "IsPubliclyVisible", "DisplayName" });

        migrationBuilder.AddForeignKey(
            name: "FK_Courses_TeacherProfiles_OwnerTeacherId",
            schema: "content",
            table: "Courses",
            column: "OwnerTeacherId",
            principalSchema: "identity",
            principalTable: "TeacherProfiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Courses_TeacherProfiles_OwnerTeacherId",
            schema: "content",
            table: "Courses");
        migrationBuilder.DropTable(name: "TeacherProfiles", schema: "identity");
    }
}
