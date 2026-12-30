using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612300003_AddStudentAccountDeletion")]
public sealed class AddStudentAccountDeletion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(name: "DeletedAt", schema: "identity", table: "StudentAccounts", type: "datetimeoffset", nullable: true);
        migrationBuilder.AddCheckConstraint(name: "CK_StudentAccounts_Status", schema: "identity", table: "StudentAccounts", sql: "[Status] IN (1, 2, 3, 4)");
        migrationBuilder.AddCheckConstraint(name: "CK_StudentAccounts_DeletedAt", schema: "identity", table: "StudentAccounts", sql: "([Status] = 4 AND [DeletedAt] IS NOT NULL) OR ([Status] <> 4 AND [DeletedAt] IS NULL)");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_StudentAccounts_DeletedAt", schema: "identity", table: "StudentAccounts");
        migrationBuilder.DropCheckConstraint(name: "CK_StudentAccounts_Status", schema: "identity", table: "StudentAccounts");
        migrationBuilder.DropColumn(name: "DeletedAt", schema: "identity", table: "StudentAccounts");
    }
}
