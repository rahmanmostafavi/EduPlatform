using EduPlatform.Application.Identity;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Adapter that keeps teacher OTP challenges isolated from student purposes.</summary>
public sealed class TeacherOneTimePasswordService(IOneTimePasswordService otpStore) : ITeacherOneTimePasswordService
{
    private const string TeacherSignupPurpose = "teacher.signup";

    public Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
        otpStore.RequestCodeAsync(phoneNumberE164, TeacherSignupPurpose, cancellationToken);

    public Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken) =>
        otpStore.VerifyCodeAsync(phoneNumberE164, code, TeacherSignupPurpose, cancellationToken);
}
