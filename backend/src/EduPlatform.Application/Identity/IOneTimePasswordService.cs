namespace EduPlatform.Application.Identity;

/// <summary>Application port for issuing and verifying phone one-time passwords.</summary>
/// <remarks>Concrete implementation must enforce expiry, attempt limits, replay prevention, and delivery-provider abstraction.</remarks>
public interface IOneTimePasswordService
{
    Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken);

    Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken);
}
