namespace EduPlatform.Application.Commerce;

/// <summary>Provider inquiry outcomes. Unknown and Pending must never be treated as unpaid.</summary>
public enum PaymentInquiryOutcome
{
    Pending = 1,
    Paid = 2,
    DefinitelyNotPaid = 3,
    Unknown = 4
}

/// <summary>Inquiry is correlated using durable attempt identity and the original idempotency key.</summary>
public sealed record PaymentInquiryRequest(
    Guid AttemptId,
    Guid PurchaseId,
    string ProviderCode,
    string IdempotencyKey,
    string? ProviderPaymentReference);

/// <summary>
/// Paid outcome must include a server-to-server verified result compatible with the confirmation flow.
/// Non-paid outcomes carry no monetary or transaction claims.
/// </summary>
public sealed record PaymentInquiryResult(
    PaymentInquiryOutcome Outcome,
    PaymentVerificationResult? VerifiedPayment,
    string? ProviderStatusCode,
    DateTimeOffset CheckedAt)
{
    /// <summary>Rejects malformed adapter responses before they can affect reconciliation state.</summary>
    public void Validate()
    {
        if (CheckedAt == default)
            throw new ArgumentOutOfRangeException(nameof(CheckedAt), "Inquiry timestamp is required.");
        if (ProviderStatusCode is not null && ProviderStatusCode.Trim().Length > 100)
            throw new ArgumentException("Provider status code is too long.", nameof(ProviderStatusCode));

        if (Outcome == PaymentInquiryOutcome.Paid)
        {
            var verified = VerifiedPayment;
            if (verified is null || !verified.IsVerified ||
                string.IsNullOrWhiteSpace(verified.TransactionReference) ||
                string.IsNullOrWhiteSpace(verified.CurrencyCode) ||
                verified.ChargedAmount is null or < 0 ||
                verified.GatewayFeeAmount is null or < 0 ||
                verified.VerifiedAt is null)
                throw new InvalidOperationException("Paid inquiry must contain a complete verified payment.");
            if (verified.GatewayFeeAmount > verified.ChargedAmount)
                throw new InvalidOperationException("Gateway fee cannot exceed the charged amount.");
            return;
        }

        if (Outcome is not (PaymentInquiryOutcome.Pending or PaymentInquiryOutcome.DefinitelyNotPaid or PaymentInquiryOutcome.Unknown))
            throw new ArgumentOutOfRangeException(nameof(Outcome));
        if (VerifiedPayment is not null)
            throw new InvalidOperationException("Non-paid inquiry outcomes must not include payment claims.");
    }

    public static PaymentInquiryResult Pending(DateTimeOffset at, string? statusCode = null) =>
        new(PaymentInquiryOutcome.Pending, null, statusCode, at);

    public static PaymentInquiryResult Unknown(DateTimeOffset at, string? statusCode = null) =>
        new(PaymentInquiryOutcome.Unknown, null, statusCode, at);

    public static PaymentInquiryResult DefinitelyNotPaid(DateTimeOffset at, string? statusCode = null) =>
        new(PaymentInquiryOutcome.DefinitelyNotPaid, null, statusCode, at);

    public static PaymentInquiryResult Paid(PaymentVerificationResult verified, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(verified);
        if (!verified.IsVerified || string.IsNullOrWhiteSpace(verified.TransactionReference) ||
            string.IsNullOrWhiteSpace(verified.CurrencyCode) || verified.ChargedAmount is null ||
            verified.GatewayFeeAmount is null || verified.VerifiedAt is null)
            throw new ArgumentException("Paid inquiry requires a complete verified provider result.", nameof(verified));
        return new(PaymentInquiryOutcome.Paid, verified, null, at);
    }
}

/// <summary>Optional provider capability; gateways need not implement it until inquiry is supported.</summary>
public interface IPaymentGatewayInquiry
{
    Task<PaymentInquiryResult> InquiryAsync(PaymentInquiryRequest request, CancellationToken cancellationToken);
}
