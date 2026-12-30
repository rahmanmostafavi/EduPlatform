namespace EduPlatform.Api.Payments;

/// <summary>
/// Applies provider-neutral bounds to untrusted browser/provider callback data before
/// passing it to a payment adapter.
/// </summary>
public static class PaymentCallbackPayloadValidator
{
    public const int MaximumEntries = 64;
    public const int MaximumKeyLength = 128;
    public const int MaximumValueLength = 4096;

    public static bool IsValid(IReadOnlyDictionary<string, string>? callbackData)
    {
        if (callbackData is null || callbackData.Count > MaximumEntries)
            return false;

        return callbackData.All(pair =>
            !string.IsNullOrWhiteSpace(pair.Key) &&
            pair.Key.Length <= MaximumKeyLength &&
            pair.Value is not null &&
            pair.Value.Length <= MaximumValueLength);
    }
}
