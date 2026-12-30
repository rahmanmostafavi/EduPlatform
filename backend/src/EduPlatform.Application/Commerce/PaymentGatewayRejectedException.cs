namespace EduPlatform.Application.Commerce;

/// <summary>
/// Indicates an explicit, definitive rejection returned by the payment provider.
/// Do not use for timeouts, cancellations, connection failures, or ambiguous responses.
/// </summary>
public sealed class PaymentGatewayRejectedException(string failureCode)
    : Exception("The payment provider explicitly rejected checkout initiation.")
{
    public string FailureCode { get; } =
        string.IsNullOrWhiteSpace(failureCode)
            ? throw new ArgumentException("A provider failure code is required.", nameof(failureCode))
            : failureCode.Trim();
}
