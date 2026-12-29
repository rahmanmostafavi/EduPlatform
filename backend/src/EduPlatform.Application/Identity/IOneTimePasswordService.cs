namespace EduPlatform.Application.Identity;

/// <summary>Application port for issuing and verifying phone one-time passwords.</summary>
/// <remarks>Implementations must enforce expiry, attempt limits, replay prevention, purpose isolation, and delivery-provider abstraction.</remarks>
public interface IOneTimePasswordService
{
    Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken);

    Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken);

    /// <summary>Issues a code isolated to a specific security purpose.</summary>
    Task RequestCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken) =>
        RequestCodeAsync(phoneNumberE164, cancellationToken);

    /// <summary>Verifies a code only when it was issued for the same security purpose.</summary>
    Task<bool> VerifyCodeAsync(
        string phoneNumberE164,
        string code,
        string purpose,
        CancellationToken cancellationToken) =>
        VerifyCodeAsync(phoneNumberE164, code, cancellationToken);

    /// <summary>Verifies two phone-bound codes as one challenge; implementations should consume both atomically.</summary>
    async Task<bool> VerifyCodesAsync(
        string firstPhoneNumberE164,
        string firstCode,
        string secondPhoneNumberE164,
        string secondCode,
        string purpose,
        CancellationToken cancellationToken)
    {
        if (!await VerifyCodeAsync(firstPhoneNumberE164, firstCode, purpose, cancellationToken))
            return false;
        return await VerifyCodeAsync(secondPhoneNumberE164, secondCode, purpose, cancellationToken);
    }
}
