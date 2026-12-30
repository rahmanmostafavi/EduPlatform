using EduPlatform.Application.Identity;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Adapter over a separately constructed OTP store for teacher-only verification.</summary>
public sealed class TeacherOneTimePasswordService(IOneTimePasswordService isolatedOtpStore) : ITeacherOneTimePasswordService
{
    public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        isolatedOtpStore.RequestCodeAsync(phoneNumberE164, cancellationToken);

    public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) =>
        isolatedOtpStore.VerifyCodeAsync(phoneNumberE164, code, cancellationToken);
}
