namespace EduPlatform.Application.Identity;

/// <summary>Application port for issuing and verifying phone one-time passwords.</summary>
/// <remarks>Implementations must enforce expiry, attempt limits, replay prevention, purpose isolation, and delivery-provider abstraction.</remarks>
public interface IOneTimePasswordService
{
    Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken);

    Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken);

    /// <summary>Issues a code isolated to a specific security purpose.</summary>
    /// <remarks>Legacy implementations fail closed rather than silently issuing an unscoped code.</remarks>
    Task RequestCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken) =>
        Task.FromException(new NotSupportedException("Purpose-bound OTP issuance is not supported by this implementation."));

    /// <summary>Invalidates the latest pending or active challenge for a phone and purpose.</summary>
    /// <remarks>Implementations that cannot invalidate persisted challenges must fail closed by returning false.</remarks>
    Task<bool> InvalidateCodeAsync(string phoneNumberE164, string purpose, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    /// <summary>Verifies a code only when it was issued for the same security purpose.</summary>
    /// <remarks>Legacy implementations fail closed rather than accepting an unscoped code.</remarks>
    Task<bool> VerifyCodeAsync(
        string phoneNumberE164,
        string code,
        string purpose,
        CancellationToken cancellationToken) =>
        Task.FromResult(false);

    /// <summary>Verifies and consumes two phone-bound codes as one indivisible challenge.</summary>
    /// <remarks>Implementations that cannot guarantee atomic pair verification must fail closed.</remarks>
    Task<bool> VerifyCodesAsync(
        string firstPhoneNumberE164,
        string firstCode,
        string secondPhoneNumberE164,
        string secondCode,
        string purpose,
        CancellationToken cancellationToken) =>
        Task.FromResult(false);
}
