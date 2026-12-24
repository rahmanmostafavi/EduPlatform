namespace EduPlatform.Application.Identity;

/// <summary>Outbound channel for OTP delivery. Implementations must not persist or log plaintext codes.</summary>
public interface IOneTimePasswordDelivery
{
    Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken);
}
