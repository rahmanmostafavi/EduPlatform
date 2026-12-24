namespace EduPlatform.Application.Commerce;

/// <summary>
/// Verifies a payment directly with the configured provider, then delegates the purchase and
/// entitlement update to one database transaction. Browser redirects and callback fields are
/// treated only as lookup hints and are never accepted as evidence of payment.
/// </summary>
public sealed class ConfirmCoursePaymentService(
    IPaymentGatewayResolver gateways,
    ICoursePaymentConfirmationRepository confirmations)
{
    public async Task ConfirmAsync(
        string providerCode,
        PaymentVerificationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerCode);
        ArgumentNullException.ThrowIfNull(request);
        if (request.PurchaseId == Guid.Empty)
            throw new ArgumentException("A purchase identifier is required.", nameof(request));

        var normalizedProviderCode = providerCode.Trim().ToLowerInvariant();
        if (normalizedProviderCode.Length > 40)
            throw new ArgumentException("Payment provider code cannot exceed 40 characters.", nameof(providerCode));

        var gateway = gateways.Resolve(normalizedProviderCode);
        if (!string.Equals(gateway.ProviderCode, normalizedProviderCode, StringComparison.Ordinal))
            throw new InvalidOperationException("The resolved payment gateway does not match the requested provider.");

        var verification = await gateway.VerifyAsync(request, cancellationToken);
        if (!verification.IsVerified)
            throw new InvalidOperationException("The payment provider did not verify this transaction.");

        if (string.IsNullOrWhiteSpace(verification.TransactionReference) ||
            string.IsNullOrWhiteSpace(verification.CurrencyCode) ||
            verification.ChargedAmount is null ||
            verification.GatewayFeeAmount is null ||
            verification.VerifiedAt is null)
            throw new InvalidOperationException("The payment provider returned an incomplete verification result.");

        await confirmations.ConfirmVerifiedPaymentAsync(
            request.PurchaseId,
            normalizedProviderCode,
            verification,
            cancellationToken);
    }
}
