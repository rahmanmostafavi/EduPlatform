using EduPlatform.Domain.Commerce;
namespace EduPlatform.Application.Commerce;
public sealed record PaymentAttemptStartContext(PaymentAttempt Attempt,long Amount,string CurrencyCode,string Description);
public sealed record PaymentAttemptVerificationContext(Guid AttemptId,Guid PurchaseId,string ProviderCode,string ProviderPaymentReference,PaymentAttemptStatus Status);
public sealed record PaymentAttemptInquiryContext(Guid AttemptId,Guid PurchaseId,string ProviderCode,string IdempotencyKey,string? ProviderPaymentReference,DateTimeOffset CreatedAt,int InquiryCount,DateTimeOffset? NextInquiryAt,PaymentAttemptStatus Status);
public interface IPaymentAttemptRepository
{
    Task<PaymentAttemptStartContext> BeginAsync(Guid purchaseId,Guid studentId,string providerCode,string idempotencyKey,DateTimeOffset createdAt,DateTimeOffset expiresAt,CancellationToken cancellationToken);
    Task MarkInitiatedAsync(Guid attemptId,PaymentInitiationResult result,DateTimeOffset initiatedAt,CancellationToken cancellationToken);
    Task MarkFailedAsync(Guid attemptId,string failureCode,DateTimeOffset failedAt,CancellationToken cancellationToken);
    Task<PaymentAttemptVerificationContext> GetForVerificationAsync(Guid attemptId,CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentAttemptInquiryContext>> ClaimDueForInquiryAsync(DateTimeOffset now,Guid leaseId,DateTimeOffset leaseUntil,int batchSize,CancellationToken cancellationToken);
    Task RecordInquiryAsync(Guid attemptId,Guid leaseId,string outcome,DateTimeOffset checkedAt,DateTimeOffset? nextInquiryAt,string? errorCode,CancellationToken cancellationToken);
    Task<int> ExpireDueAsync(DateTimeOffset now,CancellationToken cancellationToken);
}
