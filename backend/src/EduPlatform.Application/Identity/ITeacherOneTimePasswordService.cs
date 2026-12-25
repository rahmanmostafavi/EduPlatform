namespace EduPlatform.Application.Identity;

/// <summary>OTP channel dedicated to teacher identities; it must not share codes with student sign-in.</summary>
public interface ITeacherOneTimePasswordService
{
    Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken);
    Task<bool> VerifyCodeAsync(string phoneNumberE164, string code, CancellationToken cancellationToken);
}
