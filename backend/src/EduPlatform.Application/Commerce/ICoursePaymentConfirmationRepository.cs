using EduPlatform.Domain.Commerce;

namespace EduPlatform.Application.Commerce;

/// <summary>
/// Atomically records a provider-verified payment and grants the matching course entitlement.
/// Implementations must make repeated confirmation of the same transaction idempotent.
/// </summary>
public interface ICoursePaymentConfirmationRepository
{
    Task ConfirmVerifiedPaymentAsync(
        Guid purchaseId,
        string providerCode,
        PaymentVerificationResult verification,
        CancellationToken cancellationToken);
}
