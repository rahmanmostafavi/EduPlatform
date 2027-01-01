using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace EduPlatform.Infrastructure.Persistence;
public sealed class ExceptionalRecoveryCaseConfiguration:IEntityTypeConfiguration<ExceptionalRecoveryCase>
{
 public void Configure(EntityTypeBuilder<ExceptionalRecoveryCase> e)
 {
  e.ToTable("ExceptionalRecoveryCases","identity",t=>{
   t.HasCheckConstraint("CK_ExceptionalRecoveryCases_Status","[Status] IN (1,2,3,4,5,6)");
   t.HasCheckConstraint("CK_ExceptionalRecoveryCases_ReviewApproval","[ReviewerAdminAccountId] IS NULL OR [ApproverAdminAccountId] IS NULL OR [ReviewerAdminAccountId] <> [ApproverAdminAccountId]");
   t.HasCheckConstraint("CK_ExceptionalRecoveryCases_FinalDecision","([FinalDecisionAt] IS NULL AND [ApproverAdminAccountId] IS NULL AND [ClosedAt] IS NULL AND [RetentionDeadline] IS NULL) OR ([FinalDecisionAt] IS NOT NULL AND [ApproverAdminAccountId] IS NOT NULL AND (([ClosedAt] IS NULL AND [RetentionDeadline] IS NULL) OR ([ClosedAt] IS NOT NULL AND [RetentionDeadline] IS NOT NULL AND [RetentionDeadline] > [ClosedAt])))");
   t.HasCheckConstraint("CK_ExceptionalRecoveryCases_LegalHold","([IsUnderLegalHold]=1 AND [LegalHoldPlacedAt] IS NOT NULL AND [LegalHoldPlacedByAdminAccountId] IS NOT NULL AND [LegalHoldReference] IS NOT NULL AND [LegalHoldReleasedAt] IS NULL AND [LegalHoldReleasedByAdminAccountId] IS NULL) OR ([IsUnderLegalHold]=0 AND (([LegalHoldPlacedAt] IS NULL AND [LegalHoldPlacedByAdminAccountId] IS NULL AND [LegalHoldReleasedAt] IS NULL AND [LegalHoldReleasedByAdminAccountId] IS NULL) OR ([LegalHoldPlacedAt] IS NOT NULL AND [LegalHoldPlacedByAdminAccountId] IS NOT NULL AND [LegalHoldReleasedAt] IS NOT NULL AND [LegalHoldReleasedByAdminAccountId] IS NOT NULL)))");
  });
  e.HasKey(x=>x.Id);e.Property(x=>x.Id).ValueGeneratedNever();e.Property(x=>x.ProposedPhoneNumberE164).HasMaxLength(13).IsRequired();
  e.Property(x=>x.Status).HasConversion<int>();e.Property(x=>x.ReviewDecisionCode).HasMaxLength(40);e.Property(x=>x.FinalDecisionCode).HasMaxLength(40);e.Property(x=>x.LegalHoldReference).HasMaxLength(160);e.Property(x=>x.RowVersion).IsRowVersion();
  e.HasOne<StudentAccount>().WithMany().HasForeignKey(x=>x.StudentAccountId).OnDelete(DeleteBehavior.Restrict);
  e.HasOne<AdminAccount>().WithMany().HasForeignKey(x=>x.ReviewerAdminAccountId).OnDelete(DeleteBehavior.Restrict);
  e.HasOne<AdminAccount>().WithMany().HasForeignKey(x=>x.ApproverAdminAccountId).OnDelete(DeleteBehavior.Restrict);
  e.HasIndex(x=>new{x.StudentAccountId,x.SubmittedAt});e.HasIndex(x=>new{x.IsUnderLegalHold,x.RetentionDeadline});e.HasIndex(x=>x.Status);
 }
}
public sealed class ExceptionalRecoveryEvidenceConfiguration:IEntityTypeConfiguration<ExceptionalRecoveryEvidence>
{
 public void Configure(EntityTypeBuilder<ExceptionalRecoveryEvidence> e)
 {
  e.ToTable("ExceptionalRecoveryEvidence","identity",t=>{
   t.UseSqlOutputClause(false);
   t.HasCheckConstraint("CK_RecoveryEvidence_Category","[Category] IN (1,2,3,4)");
   t.HasCheckConstraint("CK_RecoveryEvidence_Digest","([DeletedAt] IS NULL AND DATALENGTH([Sha256Digest])=32) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([Sha256Digest])=0)");
   t.HasCheckConstraint("CK_RecoveryEvidence_Nonce","([DeletedAt] IS NULL AND DATALENGTH([Nonce])=12) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([Nonce])=0)");
   t.HasCheckConstraint("CK_RecoveryEvidence_Tag","([DeletedAt] IS NULL AND DATALENGTH([AuthenticationTag])=16) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([AuthenticationTag])=0)");
   t.HasCheckConstraint("CK_RecoveryEvidence_Ciphertext","([DeletedAt] IS NULL AND DATALENGTH([EncryptedSnapshot]) BETWEEN 1 AND 1048576) OR ([DeletedAt] IS NOT NULL AND DATALENGTH([EncryptedSnapshot])=0)");
   t.HasCheckConstraint("CK_RecoveryEvidence_KeyId","([DeletedAt] IS NULL AND LEN([EncryptionKeyId]) BETWEEN 1 AND 80) OR ([DeletedAt] IS NOT NULL AND [EncryptionKeyId]=N'')");
  });
  e.HasKey(x=>x.Id);e.Property(x=>x.Id).ValueGeneratedNever();e.Property(x=>x.Category).HasConversion<int>();e.Property(x=>x.SourceType).HasMaxLength(40);e.Property(x=>x.SourceRecordId).HasMaxLength(128);e.Property(x=>x.Sha256Digest).HasColumnType("varbinary(32)");e.Property(x=>x.EncryptedSnapshot).HasColumnType("varbinary(max)");e.Property(x=>x.Nonce).HasColumnType("varbinary(12)");e.Property(x=>x.AuthenticationTag).HasColumnType("varbinary(16)");e.Property(x=>x.EncryptionKeyId).HasMaxLength(80);
  e.HasOne<ExceptionalRecoveryCase>().WithMany().HasForeignKey(x=>x.CaseId).OnDelete(DeleteBehavior.Restrict);e.HasIndex(x=>new{x.CaseId,x.CapturedAt});
 }
}
public sealed class ExceptionalRecoveryEvidenceAccessConfiguration:IEntityTypeConfiguration<ExceptionalRecoveryEvidenceAccess>
{
 public void Configure(EntityTypeBuilder<ExceptionalRecoveryEvidenceAccess> e)
 {
  e.ToTable("ExceptionalRecoveryEvidenceAccess","identity",t=>{ t.HasCheckConstraint("CK_RecoveryEvidenceAccess_Actor","([IsSystemActor]=1 AND [ActorAdminAccountId] IS NULL) OR ([IsSystemActor]=0 AND [ActorAdminAccountId] IS NOT NULL)"); t.HasCheckConstraint("CK_RecoveryEvidenceAccess_Action","[Action] IN (1,2,3,4,5,6,7,8)"); });e.HasKey(x=>x.Id);e.Property(x=>x.Id).ValueGeneratedNever();e.Property(x=>x.Action).HasConversion<int>();e.Property(x=>x.CorrelationId).HasMaxLength(80);
  e.HasOne<ExceptionalRecoveryCase>().WithMany().HasForeignKey(x=>x.CaseId).OnDelete(DeleteBehavior.Restrict);e.HasOne<ExceptionalRecoveryEvidence>().WithMany().HasForeignKey(x=>x.EvidenceId).OnDelete(DeleteBehavior.Restrict);e.HasOne<AdminAccount>().WithMany().HasForeignKey(x=>x.ActorAdminAccountId).OnDelete(DeleteBehavior.Restrict);e.HasIndex(x=>new{x.CaseId,x.OccurredAt});
 }
}
public sealed class ExceptionalRecoveryLegalHoldEventConfiguration : IEntityTypeConfiguration<ExceptionalRecoveryLegalHoldEvent>
{
 public void Configure(EntityTypeBuilder<ExceptionalRecoveryLegalHoldEvent> e)
 {
  e.ToTable("ExceptionalRecoveryLegalHoldEvents", "identity", t => {
   t.HasCheckConstraint("CK_RecoveryLegalHoldEvents_Action", "[Action] IN (1,2)");
   t.HasCheckConstraint("CK_RecoveryLegalHoldEvents_Reference", "([Action]=1 AND [Reference] IS NOT NULL AND LEN([Reference]) BETWEEN 1 AND 160) OR ([Action]=2 AND [Reference] IS NULL)");
  });
  e.HasKey(x=>x.Id); e.Property(x=>x.Id).ValueGeneratedNever();
  e.Property(x=>x.Action).HasConversion<int>(); e.Property(x=>x.Reference).HasMaxLength(160);
  e.HasOne<ExceptionalRecoveryCase>().WithMany().HasForeignKey(x=>x.CaseId).OnDelete(DeleteBehavior.Restrict);
  e.HasOne<AdminAccount>().WithMany().HasForeignKey(x=>x.ActorAdminAccountId).OnDelete(DeleteBehavior.Restrict);
  e.HasIndex(x=>new{x.CaseId,x.OccurredAt});
 }
}
