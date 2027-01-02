using System.Data;
using EduPlatform.Application.Identity;
using Microsoft.EntityFrameworkCore;
namespace EduPlatform.Infrastructure.Persistence;
/// <summary>Reads account-scoped recovery evidence, joining an ambient transaction when one exists.</summary>
public sealed class ExceptionalRecoveryEvidenceSource(EduPlatformDbContext dbContext):IExceptionalRecoveryEvidenceSource
{
 public async Task<ExceptionalRecoverySourceSnapshot?> ReadForCaseAsync(Guid caseId,CancellationToken cancellationToken)
 {
  if(caseId==Guid.Empty) throw new ArgumentException("Recovery case ID is required.",nameof(caseId));
  var ownsTransaction=dbContext.Database.CurrentTransaction is null;
  await using var transaction=ownsTransaction?await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable,cancellationToken):null;
  var recoveryCase=await dbContext.ExceptionalRecoveryCases.AsNoTracking().Where(x=>x.Id==caseId)
   .Select(x=>new{x.Id,x.StudentAccountId}).SingleOrDefaultAsync(cancellationToken);
  if(recoveryCase is null){if(transaction is not null)await transaction.RollbackAsync(cancellationToken);return null;}
  var accountId=recoveryCase.StudentAccountId;
  var purchases=await dbContext.CoursePurchases.AsNoTracking().Where(x=>x.StudentAccountId==accountId).OrderBy(x=>x.CreatedAt)
   .Select(x=>new RecoveryPurchaseSource(x.Id,x.CourseId,x.CourseVersionId,x.CreatedAt,x.CompletedAt,x.CurrencyCode,x.ListPriceAmount,x.DiscountAmount,x.AmountDue,x.Status,x.PaymentProviderCode,x.ProviderTransactionReference,x.GatewayFeeAmount,x.TeacherRevenueShareBasisPoints)).ToListAsync(cancellationToken);
  var attempts=await dbContext.PaymentAttempts.AsNoTracking().Where(x=>dbContext.CoursePurchases.Any(p=>p.Id==x.CoursePurchaseId&&p.StudentAccountId==accountId)).OrderBy(x=>x.CreatedAt)
   .Select(x=>new RecoveryPaymentAttemptSource(x.Id,x.CoursePurchaseId,x.ProviderCode,x.ProviderPaymentReference,x.Status,x.CreatedAt,x.ExpiresAt,x.InitiatedAt,x.SucceededAt,x.InquiryCount,x.LastInquiryAt,x.LastInquiryOutcome)).ToListAsync(cancellationToken);
  var ledger=await dbContext.CourseRevenueLedgerTransactions.AsNoTracking().Where(x=>dbContext.CoursePurchases.Any(p=>p.Id==x.CoursePurchaseId&&p.StudentAccountId==accountId)).OrderBy(x=>x.PostedAt)
   .Select(x=>new RecoveryRevenueLedgerSource(x.Id,x.CoursePurchaseId,x.SourceReference,x.CurrencyCode,x.GrossAmount,x.GatewayFeeAmount,x.NetAmount,x.PostedAt,
    x.Lines.OrderBy(l=>l.LineNumber).Select(l=>new RecoveryRevenueLedgerLineSource(l.LineNumber,l.AccountCode,l.Direction,l.Amount)).ToList())).ToListAsync(cancellationToken);
  var sessions=await dbContext.StudentSessions.AsNoTracking().Where(x=>x.StudentAccountId==accountId).OrderBy(x=>x.CreatedAt)
   .Select(x=>new RecoverySessionSource(x.Id,x.CreatedAt,x.LastActivityAt,x.RefreshTokenExpiresAt,x.RevokedAt,x.DeviceLabel!=null)).ToListAsync(cancellationToken);
  var events=await dbContext.SecurityAuditEvents.AsNoTracking().Where(x=>x.AccountId==accountId).OrderBy(x=>x.OccurredAt)
   .Select(x=>new RecoverySecurityEventSource(x.Id,x.OccurredAt,x.EventType,x.Outcome)).ToListAsync(cancellationToken);
  if(transaction is not null)await transaction.CommitAsync(cancellationToken);
  return new ExceptionalRecoverySourceSnapshot(recoveryCase.Id,accountId,purchases,attempts,ledger,sessions,events);
 }
}
