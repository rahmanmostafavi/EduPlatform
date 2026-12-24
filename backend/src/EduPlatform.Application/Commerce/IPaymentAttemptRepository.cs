using EduPlatform.Domain.Commerce;
namespace EduPlatform.Application.Commerce;
public sealed record PaymentAttemptStartContext(PaymentAttempt Attempt,long Amount,string CurrencyCode,string Description);
public interface IPaymentAttemptRepository
{
    Task<PaymentAttemptStartContext> BeginAsync(Guid purchaseId,Guid studentId,string providerCode,string idempotencyKey,DateTimeOffset createdAt,DateTimeOffset expiresAt,CancellationToken cancellationToken);
    Task MarkInitiatedAsync(Guid attemptId,PaymentInitiationResult result,DateTimeOffset initiatedAt,CancellationToken cancellationToken);
    Task MarkFailedAsync(Guid attemptId,string failureCode,DateTimeOffset failedAt,CancellationToken cancellationToken);
}
