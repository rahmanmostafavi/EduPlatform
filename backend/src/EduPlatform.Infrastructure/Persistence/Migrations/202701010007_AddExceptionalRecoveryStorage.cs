using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace EduPlatform.Infrastructure.Persistence.Migrations;
[DbContext(typeof(EduPlatformDbContext))]
[Migration("202701010007_AddExceptionalRecoveryStorage")]
public sealed class AddExceptionalRecoveryStorage:Migration
{
 protected override void Up(MigrationBuilder m)
 {
  m.CreateTable("ExceptionalRecoveryCases","identity",c=>new{
   Id=c.Column<Guid>("uniqueidentifier",nullable:false),StudentAccountId=c.Column<Guid>("uniqueidentifier",nullable:false),
   ProposedPhoneNumberE164=c.Column<string>("nvarchar(13)",maxLength:13,nullable:false),Status=c.Column<int>("int",nullable:false),
   SubmittedAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:false),ReviewerAdminAccountId=c.Column<Guid>("uniqueidentifier",nullable:true),
   ReviewedAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:true),ReviewDecisionCode=c.Column<string>("nvarchar(40)",maxLength:40,nullable:true),
   ApproverAdminAccountId=c.Column<Guid>("uniqueidentifier",nullable:true),FinalDecisionAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:true),
   FinalDecisionCode=c.Column<string>("nvarchar(40)",maxLength:40,nullable:true),RetentionDeadline=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:true),
   IsUnderLegalHold=c.Column<bool>("bit",nullable:false,defaultValue:false),LegalHoldReference=c.Column<string>("nvarchar(160)",maxLength:160,nullable:true),
   LegalHoldPlacedAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:true),LegalHoldPlacedByAdminAccountId=c.Column<Guid>("uniqueidentifier",nullable:true),
   LegalHoldReleasedAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:true),LegalHoldReleasedByAdminAccountId=c.Column<Guid>("uniqueidentifier",nullable:true),
   RowVersion=c.Column<byte[]>("rowversion",rowVersion:true,nullable:false)
  },constraints:t=>{
   t.PrimaryKey("PK_ExceptionalRecoveryCases",x=>x.Id);
   t.ForeignKey("FK_RecoveryCases_Student",x=>x.StudentAccountId,"StudentAccounts","Id","identity",onDelete:ReferentialAction.Restrict);
   t.ForeignKey("FK_RecoveryCases_Reviewer",x=>x.ReviewerAdminAccountId,"AdminAccounts","Id","identity",onDelete:ReferentialAction.Restrict);
   t.ForeignKey("FK_RecoveryCases_Approver",x=>x.ApproverAdminAccountId,"AdminAccounts","Id","identity",onDelete:ReferentialAction.Restrict);
   t.CheckConstraint("CK_RecoveryCases_Status","[Status] IN(1,2,3,4,5,6)");
   t.CheckConstraint("CK_RecoveryCases_ReviewApproval","[ReviewerAdminAccountId] IS NULL OR [ApproverAdminAccountId] IS NULL OR [ReviewerAdminAccountId]<>[ApproverAdminAccountId]");
   t.CheckConstraint("CK_RecoveryCases_Final","([FinalDecisionAt] IS NULL AND [RetentionDeadline] IS NULL AND [ApproverAdminAccountId] IS NULL) OR ([FinalDecisionAt] IS NOT NULL AND [RetentionDeadline] IS NOT NULL AND [ApproverAdminAccountId] IS NOT NULL)");
   t.CheckConstraint("CK_RecoveryCases_Hold","([IsUnderLegalHold]=1 AND [LegalHoldPlacedAt] IS NOT NULL AND [LegalHoldPlacedByAdminAccountId] IS NOT NULL AND [LegalHoldReference] IS NOT NULL AND [LegalHoldReleasedAt] IS NULL AND [LegalHoldReleasedByAdminAccountId] IS NULL) OR ([IsUnderLegalHold]=0 AND (([LegalHoldPlacedAt] IS NULL AND [LegalHoldPlacedByAdminAccountId] IS NULL AND [LegalHoldReleasedAt] IS NULL AND [LegalHoldReleasedByAdminAccountId] IS NULL) OR ([LegalHoldPlacedAt] IS NOT NULL AND [LegalHoldPlacedByAdminAccountId] IS NOT NULL AND [LegalHoldReleasedAt] IS NOT NULL AND [LegalHoldReleasedByAdminAccountId] IS NOT NULL)))");
  });
  m.CreateIndex("IX_RecoveryCases_Account_Submitted","ExceptionalRecoveryCases",new[]{"StudentAccountId","SubmittedAt"},schema:"identity");
  m.CreateIndex("IX_RecoveryCases_Hold_Deadline","ExceptionalRecoveryCases",new[]{"IsUnderLegalHold","RetentionDeadline"},schema:"identity");
  m.CreateTable("ExceptionalRecoveryEvidence","identity",c=>new{
   Id=c.Column<Guid>("uniqueidentifier",nullable:false),CaseId=c.Column<Guid>("uniqueidentifier",nullable:false),Category=c.Column<int>("int",nullable:false),
   SourceType=c.Column<string>("nvarchar(40)",maxLength:40,nullable:false),SourceRecordId=c.Column<string>("nvarchar(128)",maxLength:128,nullable:false),
   CapturedAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:false),Sha256Digest=c.Column<byte[]>("binary(32)",nullable:false),
   EncryptedSnapshot=c.Column<byte[]>("varbinary(max)",nullable:false),Nonce=c.Column<byte[]>("binary(12)",nullable:false),
   AuthenticationTag=c.Column<byte[]>("binary(16)",nullable:false),EncryptionKeyId=c.Column<string>("nvarchar(80)",maxLength:80,nullable:false),
   DeletedAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:true)
  },constraints:t=>{
   t.PrimaryKey("PK_ExceptionalRecoveryEvidence",x=>x.Id);
   t.ForeignKey("FK_RecoveryEvidence_Case",x=>x.CaseId,"ExceptionalRecoveryCases","Id","identity",onDelete:ReferentialAction.Restrict);
   t.CheckConstraint("CK_RecoveryEvidence_Category","[Category] IN(1,2,3,4)");
   t.CheckConstraint("CK_RecoveryEvidence_Digest","DATALENGTH([Sha256Digest])=32");
   t.CheckConstraint("CK_RecoveryEvidence_Nonce","DATALENGTH([Nonce])=12");
   t.CheckConstraint("CK_RecoveryEvidence_Tag","DATALENGTH([AuthenticationTag])=16");
   t.CheckConstraint("CK_RecoveryEvidence_Cipher","DATALENGTH([EncryptedSnapshot]) BETWEEN 1 AND 1048576");
  });
  m.CreateIndex("IX_RecoveryEvidence_Case_Captured","ExceptionalRecoveryEvidence",new[]{"CaseId","CapturedAt"},schema:"identity");
  m.CreateTable("ExceptionalRecoveryEvidenceAccess","identity",c=>new{
   Id=c.Column<Guid>("uniqueidentifier",nullable:false),CaseId=c.Column<Guid>("uniqueidentifier",nullable:false),EvidenceId=c.Column<Guid>("uniqueidentifier",nullable:true),
   ActorAdminAccountId=c.Column<Guid>("uniqueidentifier",nullable:false),Action=c.Column<int>("int",nullable:false),OccurredAt=c.Column<DateTimeOffset>("datetimeoffset(7)",nullable:false),
   Succeeded=c.Column<bool>("bit",nullable:false),CorrelationId=c.Column<string>("nvarchar(80)",maxLength:80,nullable:false)
  },constraints:t=>{
   t.PrimaryKey("PK_ExceptionalRecoveryEvidenceAccess",x=>x.Id);
   t.ForeignKey("FK_RecoveryAccess_Case",x=>x.CaseId,"ExceptionalRecoveryCases","Id","identity",onDelete:ReferentialAction.Restrict);
   t.ForeignKey("FK_RecoveryAccess_Evidence",x=>x.EvidenceId,"ExceptionalRecoveryEvidence","Id","identity",onDelete:ReferentialAction.Restrict);
   t.ForeignKey("FK_RecoveryAccess_Admin",x=>x.ActorAdminAccountId,"AdminAccounts","Id","identity",onDelete:ReferentialAction.Restrict);
  });
  m.CreateIndex("IX_RecoveryAccess_Case_Occurred","ExceptionalRecoveryEvidenceAccess",new[]{"CaseId","OccurredAt"},schema:"identity");
  m.Sql("CREATE OR ALTER TRIGGER [identity].[TR_RecoveryAccess_AppendOnly] ON [identity].[ExceptionalRecoveryEvidenceAccess] AFTER UPDATE,DELETE AS BEGIN SET NOCOUNT ON; THROW 51020, 'Recovery evidence access audit is append-only.', 1; END;");
 }
 protected override void Down(MigrationBuilder m){m.Sql("DROP TRIGGER IF EXISTS [identity].[TR_RecoveryAccess_AppendOnly];");m.DropTable("ExceptionalRecoveryEvidenceAccess","identity");m.DropTable("ExceptionalRecoveryEvidence","identity");m.DropTable("ExceptionalRecoveryCases","identity");}
}