using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace EduPlatform.Infrastructure.Persistence.Migrations;
[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010007_AddExceptionalRecoveryStorage")]
public sealed class AddExceptionalRecoveryStorage : Migration
{
 protected override void Up(MigrationBuilder migrationBuilder)
 {
  migrationBuilder.Sql("""
SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE [identity].[ExceptionalRecoveryCases](
 [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_ExceptionalRecoveryCases] PRIMARY KEY,
 [StudentAccountId] uniqueidentifier NOT NULL,[ProposedPhoneNumberE164] nvarchar(13) NOT NULL,[Status] int NOT NULL,
 [SubmittedAt] datetimeoffset(7) NOT NULL,[ReviewerAdminAccountId] uniqueidentifier NULL,[ReviewedAt] datetimeoffset(7) NULL,
 [ReviewDecisionCode] nvarchar(40) NULL,[ApproverAdminAccountId] uniqueidentifier NULL,[FinalDecisionAt] datetimeoffset(7) NULL,
 [FinalDecisionCode] nvarchar(40) NULL,[RetentionDeadline] datetimeoffset(7) NULL,[ClosedAt] datetimeoffset(7) NULL,[IsUnderLegalHold] bit NOT NULL CONSTRAINT [DF_RecoveryCases_Hold] DEFAULT(0),
 [LegalHoldReference] nvarchar(160) NULL,[LegalHoldPlacedAt] datetimeoffset(7) NULL,[LegalHoldPlacedByAdminAccountId] uniqueidentifier NULL,
 [LegalHoldReleasedAt] datetimeoffset(7) NULL,[LegalHoldReleasedByAdminAccountId] uniqueidentifier NULL,[RowVersion] rowversion NOT NULL,
 CONSTRAINT [FK_RecoveryCases_Student] FOREIGN KEY([StudentAccountId]) REFERENCES [identity].[StudentAccounts]([Id]),
 CONSTRAINT [FK_RecoveryCases_Reviewer] FOREIGN KEY([ReviewerAdminAccountId]) REFERENCES [identity].[AdminAccounts]([Id]),
 CONSTRAINT [FK_RecoveryCases_Approver] FOREIGN KEY([ApproverAdminAccountId]) REFERENCES [identity].[AdminAccounts]([Id]),
 CONSTRAINT [CK_RecoveryCases_Status] CHECK([Status] IN(1,2,3,4,5,6)),
 CONSTRAINT [CK_RecoveryCases_ReviewApproval] CHECK([ReviewerAdminAccountId] IS NULL OR [ApproverAdminAccountId] IS NULL OR [ReviewerAdminAccountId]<>[ApproverAdminAccountId]),
 CONSTRAINT [CK_RecoveryCases_Final] CHECK(([FinalDecisionAt] IS NULL AND [ApproverAdminAccountId] IS NULL AND [ClosedAt] IS NULL AND [RetentionDeadline] IS NULL) OR ([FinalDecisionAt] IS NOT NULL AND [ApproverAdminAccountId] IS NOT NULL AND (([ClosedAt] IS NULL AND [RetentionDeadline] IS NULL) OR ([ClosedAt] IS NOT NULL AND [RetentionDeadline] IS NOT NULL AND [RetentionDeadline]>[ClosedAt])))),
 CONSTRAINT [CK_RecoveryCases_Hold] CHECK(([IsUnderLegalHold]=1 AND [LegalHoldPlacedAt] IS NOT NULL AND [LegalHoldPlacedByAdminAccountId] IS NOT NULL AND [LegalHoldReference] IS NOT NULL AND [LegalHoldReleasedAt] IS NULL AND [LegalHoldReleasedByAdminAccountId] IS NULL) OR ([IsUnderLegalHold]=0 AND (([LegalHoldPlacedAt] IS NULL AND [LegalHoldPlacedByAdminAccountId] IS NULL AND [LegalHoldReleasedAt] IS NULL AND [LegalHoldReleasedByAdminAccountId] IS NULL) OR ([LegalHoldPlacedAt] IS NOT NULL AND [LegalHoldPlacedByAdminAccountId] IS NOT NULL AND [LegalHoldReleasedAt] IS NOT NULL AND [LegalHoldReleasedByAdminAccountId] IS NOT NULL))))
);
CREATE INDEX [IX_RecoveryCases_Account_Submitted] ON [identity].[ExceptionalRecoveryCases]([StudentAccountId],[SubmittedAt]);
CREATE INDEX [IX_RecoveryCases_Hold_Deadline] ON [identity].[ExceptionalRecoveryCases]([IsUnderLegalHold],[RetentionDeadline]);
CREATE TABLE [identity].[ExceptionalRecoveryEvidence](
 [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_RecoveryEvidence] PRIMARY KEY,[CaseId] uniqueidentifier NOT NULL,[Category] int NOT NULL,
 [SourceType] nvarchar(40) NOT NULL,[SourceRecordId] nvarchar(128) NOT NULL,[CapturedAt] datetimeoffset(7) NOT NULL,
 [Sha256Digest] binary(32) NOT NULL,[EncryptedSnapshot] varbinary(max) NOT NULL,[Nonce] binary(12) NOT NULL,
 [AuthenticationTag] binary(16) NOT NULL,[EncryptionKeyId] nvarchar(80) NOT NULL,[DeletedAt] datetimeoffset(7) NULL,
 CONSTRAINT [FK_RecoveryEvidence_Case] FOREIGN KEY([CaseId]) REFERENCES [identity].[ExceptionalRecoveryCases]([Id]),
 CONSTRAINT [CK_RecoveryEvidence_Category] CHECK([Category] IN(1,2,3,4)),
 CONSTRAINT [CK_RecoveryEvidence_Digest] CHECK(DATALENGTH([Sha256Digest])=32), CONSTRAINT [CK_RecoveryEvidence_Nonce] CHECK(DATALENGTH([Nonce])=12), CONSTRAINT [CK_RecoveryEvidence_Tag] CHECK(DATALENGTH([AuthenticationTag])=16), CONSTRAINT [CK_RecoveryEvidence_Cipher] CHECK(DATALENGTH([EncryptedSnapshot]) BETWEEN 1 AND 1048576)
);
CREATE INDEX [IX_RecoveryEvidence_Case_Captured] ON [identity].[ExceptionalRecoveryEvidence]([CaseId],[CapturedAt]);
CREATE TABLE [identity].[ExceptionalRecoveryEvidenceAccess](
 [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_RecoveryEvidenceAccess] PRIMARY KEY,[CaseId] uniqueidentifier NOT NULL,
 [EvidenceId] uniqueidentifier NULL,[ActorAdminAccountId] uniqueidentifier NOT NULL,[Action] int NOT NULL,
 [OccurredAt] datetimeoffset(7) NOT NULL,[Succeeded] bit NOT NULL,[CorrelationId] nvarchar(80) NOT NULL,
 CONSTRAINT [FK_RecoveryAccess_Case] FOREIGN KEY([CaseId]) REFERENCES [identity].[ExceptionalRecoveryCases]([Id]),
 CONSTRAINT [FK_RecoveryAccess_Evidence] FOREIGN KEY([EvidenceId]) REFERENCES [identity].[ExceptionalRecoveryEvidence]([Id]),
 CONSTRAINT [FK_RecoveryAccess_Admin] FOREIGN KEY([ActorAdminAccountId]) REFERENCES [identity].[AdminAccounts]([Id])
);
CREATE INDEX [IX_RecoveryAccess_Case_Occurred] ON [identity].[ExceptionalRecoveryEvidenceAccess]([CaseId],[OccurredAt]);
CREATE OR ALTER TRIGGER [identity].[TR_RecoveryAccess_AppendOnly] ON [identity].[ExceptionalRecoveryEvidenceAccess] AFTER UPDATE,DELETE AS
BEGIN SET NOCOUNT ON; THROW 51020,'Recovery evidence access audit is append-only.',1; END;
COMMIT TRANSACTION;
""");
 }
 protected override void Down(MigrationBuilder migrationBuilder)
 {
  migrationBuilder.Sql("""
DROP TRIGGER IF EXISTS [identity].[TR_RecoveryAccess_AppendOnly];
DROP TABLE IF EXISTS [identity].[ExceptionalRecoveryEvidenceAccess];
DROP TABLE IF EXISTS [identity].[ExceptionalRecoveryEvidence];
DROP TABLE IF EXISTS [identity].[ExceptionalRecoveryCases];
""");
 }
}
