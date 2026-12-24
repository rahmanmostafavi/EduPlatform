namespace EduPlatform.Application.Commerce;

/// <summary>
/// Server-calculated payment request. Amount and currency are copied from the persisted purchase,
/// never accepted from the student client.
/// </summary>
public sealed record PaymentInitiationRequest(
    Guid PurchaseId,
    long Amount,
    string CurrencyCode,
    string Description,
    Uri CallbackUri,
    string IdempotencyKey);

/// <summary>
/// Untrusted data returned by the browser/app or provider callback. The adapter must use it only
/// to locate and verify the transaction with the provider; it is not proof of payment.
/// </summary>
public sealed record PaymentVerificationRequest(
    Guid PurchaseId,
    string? ProviderPaymentReference,
    IReadOnlyDictionary<string, string> CallbackData);

/// <summary>Provider checkout creation result.</summary>
public sealed record PaymentInitiationResult(
    string ProviderPaymentReference,
    Uri RedirectUri,
    DateTimeOffset? ExpiresAt);

/// <summary>Public result returned by the application start-payment use case.</summary>
public sealed record PaymentStartResult(
    Guid AttemptId,
    string ProviderPaymentReference,
    Uri RedirectUri,
    DateTimeOffset? ExpiresAt);

/// <summary>
/// A provider verification result. Verified monetary values must come from the provider's
/// authenticated server-to-server response, not from callback fields.
/// </summary>
public sealed record PaymentVerificationResult(
    bool IsVerified,
    string? TransactionReference,
    string? CurrencyCode,
    long? ChargedAmount,
    long? GatewayFeeAmount,
    DateTimeOffset? VerifiedAt,
    string? FailureCode)
{
    public static PaymentVerificationResult Rejected(string failureCode) =>
        new(false, null, null, null, null, null, failureCode);
}
