using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EduPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010009_AllowExceptionalRecoveryEvidenceCryptoErasure")]
public sealed class AllowExceptionalRecoveryEvidenceCryptoErasure : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Digest];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Nonce];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Tag];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Cipher];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ALTER COLUMN [Sha256Digest] varbinary(32) NOT NULL;
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ALTER COLUMN [Nonce] varbinary(12) NOT NULL;
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ALTER COLUMN [AuthenticationTag] varbinary(16) NOT NULL;
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Digest] CHECK (([DeletedAt] IS NULL AND DATALENGTH([Sha256Digest])=32) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([Sha256Digest])=0));
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Nonce] CHECK (([DeletedAt] IS NULL AND DATALENGTH([Nonce])=12) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([Nonce])=0));
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Tag] CHECK (([DeletedAt] IS NULL AND DATALENGTH([AuthenticationTag])=16) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([AuthenticationTag])=0));
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Cipher] CHECK (([DeletedAt] IS NULL AND DATALENGTH([EncryptedSnapshot]) BETWEEN 1 AND 1048576) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([EncryptedSnapshot])=0));
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_KeyId] CHECK (([DeletedAt] IS NULL AND LEN([EncryptionKeyId]) BETWEEN 1 AND 80) OR ([DeletedAt] IS NOT NULL AND [EncryptionKeyId]=N''));
""");

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
IF EXISTS (SELECT 1 FROM [identity].[ExceptionalRecoveryEvidence] WHERE [DeletedAt] IS NOT NULL)
    THROW 51030, 'Cannot revert crypto-erasure schema while erased evidence rows exist.', 1;
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_KeyId];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Digest];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Nonce];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Tag];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] DROP CONSTRAINT [CK_RecoveryEvidence_Cipher];
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ALTER COLUMN [Sha256Digest] binary(32) NOT NULL;
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ALTER COLUMN [Nonce] binary(12) NOT NULL;
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ALTER COLUMN [AuthenticationTag] binary(16) NOT NULL;
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Digest] CHECK (DATALENGTH([Sha256Digest])=32);
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Nonce] CHECK (DATALENGTH([Nonce])=12);
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Tag] CHECK (DATALENGTH([AuthenticationTag])=16);
ALTER TABLE [identity].[ExceptionalRecoveryEvidence] ADD CONSTRAINT [CK_RecoveryEvidence_Cipher] CHECK (DATALENGTH([EncryptedSnapshot]) BETWEEN 1 AND 1048576);
""");
}
