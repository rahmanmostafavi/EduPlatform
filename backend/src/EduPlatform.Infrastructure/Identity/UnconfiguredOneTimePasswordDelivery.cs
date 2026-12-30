using EduPlatform.Application.Identity;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Fail-closed fallback used until an actual SMS provider is configured.</summary>
public sealed class UnconfiguredOneTimePasswordDelivery : IOneTimePasswordDelivery
{
    public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) =>
        Task.FromException(new InvalidOperationException(
            "No OTP delivery provider is configured. Configure a production SMS adapter before enabling phone verification."));
}
