using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701020001_ConstrainExceptionalRecoveryEvidenceActions")]
public sealed class ConstrainExceptionalRecoveryEvidenceActions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE [identity].[ExceptionalRecoveryEvidenceAccess]
            ADD CONSTRAINT [CK_RecoveryEvidenceAccess_Action]
            CHECK ([Action] IN (1,2,3,4,5,6,7,8));
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE [identity].[ExceptionalRecoveryEvidenceAccess]
            DROP CONSTRAINT [CK_RecoveryEvidenceAccess_Action];
            """);
    }
}
