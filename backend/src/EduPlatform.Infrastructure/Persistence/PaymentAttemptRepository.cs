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
    public async Task<IReadOnlyList<PaymentAttemptInquiryContext>> GetDueForInquiryAsync(DateTimeOffset now,int batchSize,CancellationToken ct)
    {
        if(batchSize is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(batchSize));
        return await db.PaymentAttempts.AsNoTracking()
            .Where(x => (x.Status==PaymentAttemptStatus.Initiating ||
                         x.Status==PaymentAttemptStatus.Pending ||
                         x.Status==PaymentAttemptStatus.Expired) &&
                x.NextInquiryAt!=null && x.NextInquiryAt<=now)
            .OrderBy(x=>x.NextInquiryAt).ThenBy(x=>x.CreatedAt).Take(batchSize)
            .Select(x=>new PaymentAttemptInquiryContext(x.Id,x.CoursePurchaseId,x.ProviderCode,x.IdempotencyKey,
                x.ProviderPaymentReference,x.CreatedAt,x.InquiryCount,x.NextInquiryAt,x.Status))
            .ToListAsync(ct);
    }
    public async Task RecordInquiryAsync(Guid attemptId,string outcome,DateTimeOffset checkedAt,DateTimeOffset? nextInquiryAt,string? errorCode,CancellationToken ct)
    {
        var attempt=await db.PaymentAttempts.SingleOrDefaultAsync(x=>x.Id==attemptId,ct)
            ?? throw new KeyNotFoundException("Payment attempt not found.");
        attempt.RecordInquiry(outcome,checkedAt,nextInquiryAt,errorCode);
        await db.SaveChangesAsync(ct);
    }
    public Task<int> ExpireDueAsync(DateTimeOffset now,CancellationToken ct) =>
        db.PaymentAttempts
            .Where(x => x.Status == PaymentAttemptStatus.Pending && x.ExpiresAt <= now)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status, PaymentAttemptStatus.Expired), ct);
}
