namespace EduPlatform.Application.Commerce;

/// <summary>
/// Provider-neutral payment boundary. Implementations must authenticate provider responses
/// server-to-server and must never treat a browser redirect or callback alone as payment proof.
/// </summary>
public interface IPaymentGateway
{
    /// <summary>A stable, lowercase provider identifier persisted with the purchase.</summary>
    string ProviderCode { get; }

    /// <summary>Creates or reuses a provider checkout session for the idempotency key.</summary>
    Task<PaymentInitiationResult> InitiateAsync(
        PaymentInitiationRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Verifies the transaction with the provider and returns only provider-confirmed values.
    /// A timeout or unavailable provider must throw or return an unverified result; it must not
    /// be interpreted as a successful payment.
    /// </summary>
    Task<PaymentVerificationResult> VerifyAsync(
        PaymentVerificationRequest request,
        CancellationToken cancellationToken);
}
