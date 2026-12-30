namespace EduPlatform.Application.Commerce;

/// <summary>Loads the payment attempt server-side and verifies only its persisted provider reference.</summary>
public sealed class ConfirmCoursePaymentService(IPaymentGatewayResolver gateways,IPaymentAttemptRepository attempts,ICoursePaymentConfirmationRepository confirmations)
{
    public async Task ConfirmAsync(Guid attemptId,IReadOnlyDictionary<string,string> callbackData,CancellationToken cancellationToken)
    {
        if(attemptId==Guid.Empty) throw new ArgumentException("Payment attempt identifier is required.",nameof(attemptId));
        ArgumentNullException.ThrowIfNull(callbackData);
        var context=await attempts.GetForVerificationAsync(attemptId,cancellationToken);
        if(context.Status is not (EduPlatform.Domain.Commerce.PaymentAttemptStatus.Pending or EduPlatform.Domain.Commerce.PaymentAttemptStatus.Expired or EduPlatform.Domain.Commerce.PaymentAttemptStatus.Succeeded))
            throw new InvalidOperationException("Payment attempt is not eligible for verification.");
        if(string.IsNullOrWhiteSpace(context.ProviderPaymentReference))
            throw new InvalidOperationException("Payment attempt has no provider reference to verify.");
        var gateway=gateways.Resolve(context.ProviderCode);
        if(!string.Equals(gateway.ProviderCode,context.ProviderCode,StringComparison.Ordinal))
            throw new InvalidOperationException("Resolved gateway does not match the payment attempt.");
        var request=new PaymentVerificationRequest(context.PurchaseId,context.ProviderPaymentReference,callbackData);
        var verification=await gateway.VerifyAsync(request,cancellationToken);
        if(!verification.IsVerified) throw new InvalidOperationException("The payment provider did not verify this transaction.");
        if(string.IsNullOrWhiteSpace(verification.TransactionReference) ||
            !string.Equals(verification.TransactionReference,context.ProviderPaymentReference,StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(verification.CurrencyCode) || verification.ChargedAmount is null ||
            verification.GatewayFeeAmount is null || verification.VerifiedAt is null)
            throw new InvalidOperationException("The provider verification response is incomplete or does not match the payment attempt.");
        await confirmations.ConfirmVerifiedPaymentAsync(attemptId,verification,cancellationToken);
    }
}
