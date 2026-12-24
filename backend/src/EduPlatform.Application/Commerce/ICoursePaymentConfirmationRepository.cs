namespace EduPlatform.Application.Commerce;
public interface ICoursePaymentConfirmationRepository
{
    Task ConfirmVerifiedPaymentAsync(Guid attemptId,PaymentVerificationResult verification,CancellationToken cancellationToken);
}
