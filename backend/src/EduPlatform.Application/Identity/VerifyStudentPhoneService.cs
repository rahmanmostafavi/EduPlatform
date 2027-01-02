using System.Text.RegularExpressions;

namespace EduPlatform.Application.Identity;

/// <summary>Verifies an OTP and activates the pending student account.</summary>
public sealed class VerifyStudentPhoneService(
    IStudentAccountRepository accountRepository,
    IOneTimePasswordService oneTimePasswordService,
    TimeProvider timeProvider)
{
    private static readonly Regex IranianMobilePattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);
    private static readonly Regex OtpPattern = new("^\\d{6}$", RegexOptions.CultureInvariant);

    public async Task<bool> VerifyAsync(
        string phoneNumberE164,
        string code,
        CancellationToken cancellationToken)
    {
        // Reject malformed input before querying persistence or consuming an OTP attempt.
        if (string.IsNullOrWhiteSpace(phoneNumberE164) ||
            !IranianMobilePattern.IsMatch(phoneNumberE164) ||
            string.IsNullOrWhiteSpace(code) ||
            !OtpPattern.IsMatch(code))
        {
            return false;
        }

        // OTP consumption, pending-account activation, and the security audit
        // record share one SQL transaction. Failed-code attempts are committed.
        return await accountRepository.VerifyPendingAccountAndConsumeOtpAsync(
            phoneNumberE164,
            timeProvider.GetUtcNow(),
            token => oneTimePasswordService.VerifyCodeAsync(phoneNumberE164, code, token),
            cancellationToken);
    }
}
