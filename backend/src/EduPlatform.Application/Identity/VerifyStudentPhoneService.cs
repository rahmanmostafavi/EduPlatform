using System.Text.RegularExpressions;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Verifies an OTP and activates the pending student account.</summary>
public sealed class VerifyStudentPhoneService(
    IStudentAccountRepository accountRepository,
    IOneTimePasswordService oneTimePasswordService)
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

        var account = await accountRepository.GetByPhoneNumberAsync(phoneNumberE164, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.PendingVerification)
        {
            return false;
        }

        if (!await oneTimePasswordService.VerifyCodeAsync(phoneNumberE164, code, cancellationToken))
        {
            return false;
        }

        account.VerifyPhone();
        await accountRepository.UpdateAsync(account, cancellationToken);
        return true;
    }
}
