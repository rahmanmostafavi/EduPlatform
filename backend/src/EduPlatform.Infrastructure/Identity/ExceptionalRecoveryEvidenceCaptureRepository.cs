using System.Security.Cryptography;
using System.Text.Json;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace EduPlatform.Infrastructure.Identity;
public sealed class ExceptionalRecoveryEvidenceCaptureRepository(
 EduPlatformDbContext db,IAdminIdentityTransaction transaction,AdminAuthorizationService authorization,
 IExceptionalRecoveryEvidenceSource source,IExceptionalRecoveryEvidenceProtector protector,TimeProvider timeProvider)
 : IExceptionalRecoveryEvidenceCaptureRepository
{
 private const string SourceType="account-snapshot-v1";
 private static readonly JsonSerializerOptions JsonOptions=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=false};
 public Task<ExceptionalRecoveryEvidenceCaptureResult> CaptureAsync(Guid caseId,Guid adminAccountId,Guid adminSessionId,string correlationId,CancellationToken cancellationToken)=>
 transaction.ExecuteAsync(async ct=>{
  var recoveryCase=await db.ExceptionalRecoveryCases.FromSqlInterpolated($"""
   SELECT * FROM [identity].[ExceptionalRecoveryCases] WITH (UPDLOCK,HOLDLOCK) WHERE [Id]={caseId}
   """).SingleOrDefaultAsync(ct);
  if(recoveryCase is null) return Result(ExceptionalRecoveryEvidenceCaptureStatus.NotFound);
  var adminExists=await db.AdminAccounts.AnyAsync(x=>x.Id==adminAccountId,ct);
  if(!adminExists) return Result(ExceptionalRecoveryEvidenceCaptureStatus.Unauthorized);
  var authorized=await authorization.HasPermissionForActiveSessionAsync(adminAccountId,adminSessionId,ExceptionalRecoveryEvidenceCaptureService.RequiredPermission,ct);
  if(!authorized||recoveryCase.Status!=ExceptionalRecoveryStatus.UnderReview||recoveryCase.ReviewerAdminAccountId!=adminAccountId)
  {
   AddAudit(recoveryCase.Id,adminAccountId,correlationId,false); await db.SaveChangesAsync(ct);
   return Result(ExceptionalRecoveryEvidenceCaptureStatus.Unauthorized);
  }
  var existing=await db.ExceptionalRecoveryEvidence.AnyAsync(x=>x.CaseId==caseId&&x.SourceType==SourceType&&x.DeletedAt==null,ct);
  if(existing){AddAudit(recoveryCase.Id,adminAccountId,correlationId,true);await db.SaveChangesAsync(ct);return Result(ExceptionalRecoveryEvidenceCaptureStatus.AlreadyCaptured);}
  var snapshot=await source.ReadForCaseAsync(caseId,ct);
  if(snapshot is null||snapshot.CaseId!=caseId||snapshot.StudentAccountId!=recoveryCase.StudentAccountId)
  {
   AddAudit(recoveryCase.Id,adminAccountId,correlationId,false);await db.SaveChangesAsync(ct);
   return Result(ExceptionalRecoveryEvidenceCaptureStatus.InvalidEvidence,issues:["snapshot-case-account-binding-mismatch"]);
  }
  var issues=ExceptionalRecoveryEvidenceConsistencyValidator.Validate(snapshot);
  if(issues.Count!=0){AddAudit(recoveryCase.Id,adminAccountId,correlationId,false);await db.SaveChangesAsync(ct);return Result(ExceptionalRecoveryEvidenceCaptureStatus.InvalidEvidence,issues:issues);}
  var capturedAt=timeProvider.GetUtcNow(); var sourceRecordId=caseId.ToString("N");
  var payloads=new (RecoveryEvidenceCategory Category,object Payload)[]
  {
   (RecoveryEvidenceCategory.PaymentLedger,new PaymentLedgerSnapshot(snapshot.PaymentAttempts,snapshot.RevenueLedger)),
   (RecoveryEvidenceCategory.PurchaseRecord,new PurchaseSnapshot(snapshot.Purchases)),
   (RecoveryEvidenceCategory.SessionHistory,new SessionSnapshot(snapshot.Sessions)),
   (RecoveryEvidenceCategory.SecurityEvent,new SecurityEventSnapshot(snapshot.SecurityEvents))
  };
  foreach(var (category,payload) in payloads)
  {
   var plaintext=JsonSerializer.SerializeToUtf8Bytes(payload,payload.GetType(),JsonOptions);
   if(plaintext.Length is 0 or >1_048_576) throw new InvalidOperationException("Exceptional recovery evidence snapshot exceeds the configured size limit.");
   var encrypted=protector.Protect(caseId,category,SourceType,sourceRecordId,capturedAt,plaintext);
   db.ExceptionalRecoveryEvidence.Add(ExceptionalRecoveryEvidence.Create(caseId,category,SourceType,sourceRecordId,capturedAt,
    SHA256.HashData(plaintext),encrypted.Ciphertext,encrypted.Nonce,encrypted.AuthenticationTag,encrypted.KeyId));
  }
  AddAudit(recoveryCase.Id,adminAccountId,correlationId,true); await db.SaveChangesAsync(ct);
  return Result(ExceptionalRecoveryEvidenceCaptureStatus.Captured,payloads.Length);
 },_=>true,cancellationToken);
 private void AddAudit(Guid caseId,Guid adminId,string correlationId,bool succeeded)=>db.ExceptionalRecoveryEvidenceAccess.Add(
  ExceptionalRecoveryEvidenceAccess.Create(caseId,null,adminId,RecoveryEvidenceAction.Capture,timeProvider.GetUtcNow(),succeeded,correlationId));
 private static ExceptionalRecoveryEvidenceCaptureResult Result(ExceptionalRecoveryEvidenceCaptureStatus status,int count=0,IReadOnlyList<string>? issues=null)=>new(status,count,issues??[]);
 private sealed record PaymentLedgerSnapshot(IReadOnlyList<RecoveryPaymentAttemptSource> PaymentAttempts,IReadOnlyList<RecoveryRevenueLedgerSource> RevenueLedger);
 private sealed record PurchaseSnapshot(IReadOnlyList<RecoveryPurchaseSource> Purchases);
 private sealed record SessionSnapshot(IReadOnlyList<RecoverySessionSource> Sessions);
 private sealed record SecurityEventSnapshot(IReadOnlyList<RecoverySecurityEventSource> SecurityEvents);
}
