using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202612300001_StudentRefreshRetryRecovery")]
public sealed class StudentRefreshRetryRecovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "RefreshRequestId", schema: "identity", table: "ConsumedStudentRefreshTokens", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<byte[]>(name: "RecoveryCiphertext", schema: "identity", table: "ConsumedStudentRefreshTokens", type: "varbinary(max)", nullable: true);
        migrationBuilder.AddColumn<byte[]>(name: "RecoveryNonce", schema: "identity", table: "ConsumedStudentRefreshTokens", type: "varbinary(12)", maxLength: 12, nullable: true);
        migrationBuilder.AddColumn<byte[]>(name: "RecoveryTag", schema: "identity", table: "ConsumedStudentRefreshTokens", type: "varbinary(16)", maxLength: 16, nullable: true);
        migrationBuilder.AddColumn<string>(name: "RecoveryKeyId", schema: "identity", table: "ConsumedStudentRefreshTokens", type: "nvarchar(100)", maxLength: 100, nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(name: "RecoveryExpiresAt", schema: "identity", table: "ConsumedStudentRefreshTokens", type: "datetimeoffset", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_ConsumedStudentRefreshTokens_RecoveryExpiresAt", schema: "identity", table: "ConsumedStudentRefreshTokens", column: "RecoveryExpiresAt", filter: "[RecoveryExpiresAt] IS NOT NULL");
        migrationBuilder.CreateIndex(name: "IX_ConsumedStudentRefreshTokens_RefreshRequestId",
            schema: "identity", table: "ConsumedStudentRefreshTokens", column: "RefreshRequestId",
            unique: true, filter: "[RefreshRequestId] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_ConsumedStudentRefreshTokens_RefreshRequestId", schema: "identity", table: "ConsumedStudentRefreshTokens");
        migrationBuilder.DropIndex(name: "IX_ConsumedStudentRefreshTokens_RecoveryExpiresAt", schema: "identity", table: "ConsumedStudentRefreshTokens");
        migrationBuilder.DropColumn(name: "RefreshRequestId", schema: "identity", table: "ConsumedStudentRefreshTokens");
        migrationBuilder.DropColumn(name: "RecoveryCiphertext", schema: "identity", table: "ConsumedStudentRefreshTokens");
        migrationBuilder.DropColumn(name: "RecoveryNonce", schema: "identity", table: "ConsumedStudentRefreshTokens");
        migrationBuilder.DropColumn(name: "RecoveryTag", schema: "identity", table: "ConsumedStudentRefreshTokens");
        migrationBuilder.DropColumn(name: "RecoveryKeyId", schema: "identity", table: "ConsumedStudentRefreshTokens");
        migrationBuilder.DropColumn(name: "RecoveryExpiresAt", schema: "identity", table: "ConsumedStudentRefreshTokens");
    }
}