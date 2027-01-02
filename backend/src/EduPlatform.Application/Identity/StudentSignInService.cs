using System.Text.RegularExpressions;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>OTP sign-in flow for already activated student accounts.</summary>
public sealed class StudentSignInService(
    IStudentAccountRepository accountRepository,
    IOneTimePasswordService otpService,
    StudentSessionService sessionService)
{
    private static readonly Regex IranianMobilePattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);
    private static readonly Regex OtpPattern = new("^\\d{6}$", RegexOptions.CultureInvariant);

    public async Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumberE164) || !IranianMobilePattern.IsMatch(phoneNumberE164))
            return;

        var account = await accountRepository.GetByPhoneNumberAsync(phoneNumberE164, cancellationToken);
        if (account is not null && account.Status == StudentAccountStatus.Active)
            await otpService.RequestCodeAsync(phoneNumberE164, cancellationToken);
    }

    public async Task<CreatedStudentSession?> SignInAsync(
        string phoneNumberE164,
        string code,
        string? deviceLabel,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumberE164) ||
            !IranianMobilePattern.IsMatch(phoneNumberE164) ||
            string.IsNullOrWhiteSpace(code) ||
            !OtpPattern.IsMatch(code))
            return null;

        var account = await accountRepository.GetByPhoneNumberAsync(phoneNumberE164, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active)
            return null;

        return await sessionService.CreateAfterOtpVerificationAsync(
            account.Id,
            phoneNumberE164,
            deviceLabel,
            token => otpService.VerifyCodeAsync(phoneNumberE164, code, token),
            cancellationToken);
    }
}
