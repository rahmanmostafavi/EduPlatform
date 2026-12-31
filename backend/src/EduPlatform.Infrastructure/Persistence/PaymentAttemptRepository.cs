using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;
namespace EduPlatform.Infrastructure.Persistence;

public sealed class PaymentAttemptRepository(EduPlatformDbContext db) : IPaymentAttemptRepository
{
    public async Task<PaymentAttemptStartContext> BeginAsync(Guid purchaseId,Guid studentId,string providerCode,string idempotencyKey,DateTimeOffset createdAt,DateTimeOffset expiresAt,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var purchase=await db.CoursePurchases.SingleOrDefaultAsync(x=>x.Id==purchaseId && x.StudentAccountId==studentId,ct)
            ?? throw new KeyNotFoundException("Student purchase not found.");
        if(purchase.Status!=CoursePurchaseStatus.PendingPayment) throw new InvalidOperationException("Purchase is not awaiting payment.");
        var provider=providerCode.Trim().ToLowerInvariant(); var key=idempotencyKey.Trim();
        var existing=await db.PaymentAttempts.SingleOrDefaultAsync(x=>x.ProviderCode==provider && x.IdempotencyKey==key,ct);
        if(existing is not null)
        {
            if(existing.CoursePurchaseId!=purchase.Id) throw new InvalidOperationException("Idempotency key belongs to another purchase.");
            if(existing.Status is PaymentAttemptStatus.Failed or PaymentAttemptStatus.Expired or PaymentAttemptStatus.Succeeded)
                throw new InvalidOperationException("Attempt is no longer reusable; provide a new idempotency key.");
            await tx.CommitAsync(ct);
            return new PaymentAttemptStartContext(existing,purchase.AmountDue,purchase.CurrencyCode,purchase.CourseTitle);
        }
        var attempt=PaymentAttempt.Create(purchase.Id,provider,key,createdAt,expiresAt);
        await db.PaymentAttempts.AddAsync(attempt,ct); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new PaymentAttemptStartContext(attempt,purchase.AmountDue,purchase.CurrencyCode,purchase.CourseTitle);
    }
    public async Task MarkInitiatedAsync(Guid attemptId,PaymentInitiationResult result,DateTimeOffset initiatedAt,CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(result);
        var attempt=await db.PaymentAttempts.SingleOrDefaultAsync(x=>x.Id==attemptId,ct) ?? throw new KeyNotFoundException("Payment attempt not found.");
        attempt.MarkInitiated(result.ProviderPaymentReference,result.RedirectUri,initiatedAt,result.ExpiresAt); await db.SaveChangesAsync(ct);
    }
    public async Task MarkFailedAsync(Guid attemptId,string failureCode,DateTimeOffset failedAt,CancellationToken ct)
    {
        var attempt=await db.PaymentAttempts.SingleOrDefaultAsync(x=>x.Id==attemptId,ct) ?? throw new KeyNotFoundException("Payment attempt not found.");
        attempt.MarkFailed(failureCode,failedAt); await db.SaveChangesAsync(ct);
    }
    public async Task<PaymentAttemptVerificationContext> GetForVerificationAsync(Guid attemptId,CancellationToken ct)
    {
        var attempt=await db.PaymentAttempts.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==attemptId,ct)
            ?? throw new KeyNotFoundException("Payment attempt not found.");
        if(string.IsNullOrWhiteSpace(attempt.ProviderPaymentReference))
            throw new InvalidOperationException("Payment attempt has no provider reference to verify.");
        return new PaymentAttemptVerificationContext(attempt.Id,attempt.CoursePurchaseId,attempt.ProviderCode,attempt.ProviderPaymentReference,attempt.Status);
    }
    public async Task<IReadOnlyList<PaymentAttemptInquiryContext>> ClaimDueForInquiryAsync(DateTimeOffset now,Guid leaseId,DateTimeOffset leaseUntil,int batchSize,CancellationToken ct)
    {
        if(batchSize is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(batchSize));
        if(leaseId==Guid.Empty) throw new ArgumentException("Lease id is required.",nameof(leaseId));
        if(leaseUntil<=now) throw new ArgumentOutOfRangeException(nameof(leaseUntil));
        await db.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE TOP ({batchSize}) [commerce].[PaymentAttempts] WITH (UPDLOCK, READPAST, ROWLOCK, READCOMMITTEDLOCK)
SET [InquiryLeaseId]={leaseId}, [InquiryLeaseUntil]={leaseUntil}
WHERE [Status] IN ({(int)PaymentAttemptStatus.Initiating},{(int)PaymentAttemptStatus.Pending},{(int)PaymentAttemptStatus.Expired})
  AND [NextInquiryAt] IS NOT NULL AND [NextInquiryAt]<={now}
  AND ([InquiryLeaseUntil] IS NULL OR [InquiryLeaseUntil]<={now});",ct);
        return await db.PaymentAttempts.AsNoTracking().Where(x=>x.InquiryLeaseId==leaseId)
            .OrderBy(x=>x.NextInquiryAt).ThenBy(x=>x.CreatedAt)
            .Select(x=>new PaymentAttemptInquiryContext(x.Id,x.CoursePurchaseId,x.ProviderCode,x.IdempotencyKey,
                x.ProviderPaymentReference,x.CreatedAt,x.InquiryCount,x.NextInquiryAt,x.Status))
            .ToListAsync(ct);
    }
    public async Task RecordInquiryAsync(Guid attemptId,Guid leaseId,string outcome,DateTimeOffset checkedAt,DateTimeOffset? nextInquiryAt,string? errorCode,CancellationToken ct)
    {
        // Serialize lease-owner writes with payment confirmation. Without this transaction,
        // a worker could read an active lease, lose it to a callback that marks the attempt
        // succeeded, and then overwrite the terminal state with its stale retry result.
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var attempt=await db.PaymentAttempts.SingleOrDefaultAsync(x=>x.Id==attemptId && x.InquiryLeaseId==leaseId,ct)
            ?? throw new InvalidOperationException("Inquiry lease expired or is no longer owned by this worker.");
        attempt.RecordInquiry(leaseId,outcome,checkedAt,nextInquiryAt,errorCode);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
    public Task<int> ExpireDueAsync(DateTimeOffset now,CancellationToken ct) =>
        db.PaymentAttempts
            .Where(x => x.Status == PaymentAttemptStatus.Pending && x.ExpiresAt <= now)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status, PaymentAttemptStatus.Expired), ct);
}
