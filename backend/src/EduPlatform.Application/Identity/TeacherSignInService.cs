using System.Text.RegularExpressions;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>OTP sign-in flow for existing, independently provisioned teacher accounts.</summary>
public sealed class TeacherSignInService(
    ITeacherAccountRepository accountRepository,
    ITeacherOneTimePasswordService otpService,
    TeacherSessionService sessionService)
{
    private static readonly Regex IranianMobilePattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);
    private static readonly Regex OtpPattern = new("^\\d{6}$", RegexOptions.CultureInvariant);

    public async Task RequestCodeAsync(string phoneNumberE164, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumberE164) || !IranianMobilePattern.IsMatch(phoneNumberE164))
            return;

        var account = await accountRepository.GetByPhoneNumberAsync(phoneNumberE164, cancellationToken);
        if (account is not null && account.Status is TeacherAccountStatus.PendingVerification or TeacherAccountStatus.Active)
            await otpService.RequestCodeAsync(phoneNumberE164, cancellationToken);
    }

    public async Task<CreatedTeacherSession?> SignInAsync(
        string phoneNumberE164,
        string code,
        string? deviceLabel,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumberE164) || !IranianMobilePattern.IsMatch(phoneNumberE164) ||
            string.IsNullOrWhiteSpace(code) || !OtpPattern.IsMatch(code))
            return null;

        var account = await accountRepository.GetByPhoneNumberAsync(phoneNumberE164, cancellationToken);
        if (account is null || account.Status is not (TeacherAccountStatus.PendingVerification or TeacherAccountStatus.Active))
            return null;

        if (!await otpService.VerifyCodeAsync(phoneNumberE164, code, cancellationToken))
            return null;

        // A provisioned teacher becomes active only after proving control of the registered phone.
        if (account.Status == TeacherAccountStatus.PendingVerification)
        {
            account.VerifyPhone();
            await accountRepository.SaveChangesAsync(cancellationToken);
        }

        return await sessionService.CreateAsync(account.Id, deviceLabel, cancellationToken);
    }
}
