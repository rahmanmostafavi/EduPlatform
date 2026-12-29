using System.Text.RegularExpressions;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Two-number OTP challenge for changing an active student's sign-in phone number.</summary>
public sealed class ChangeStudentPhoneNumberService(
    IStudentAccountRepository accountRepository,
    IOneTimePasswordService oneTimePasswordService,
    TimeProvider timeProvider)
{
    public const string OtpPurpose = "student-phone-change";
    private static readonly Regex IranianMobilePattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);
    private static readonly Regex OtpPattern = new("^\\d{6}$", RegexOptions.CultureInvariant);

    public async Task<bool> RequestAsync(
        Guid accountId,
        string newPhoneNumberE164,
        CancellationToken cancellationToken)
    {
        ValidateNewPhone(newPhoneNumberE164);
        var account = await accountRepository.GetByIdAsync(accountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active ||
            string.Equals(account.PhoneNumberE164, newPhoneNumberE164, StringComparison.Ordinal))
            return false;

        if (await accountRepository.ExistsByPhoneNumberAsync(newPhoneNumberE164, cancellationToken))
            return false;

        // Separate OTP purposes prevent login/registration codes from authorizing a phone change.
        await oneTimePasswordService.RequestCodeAsync(account.PhoneNumberE164, OtpPurpose, cancellationToken);
        await oneTimePasswordService.RequestCodeAsync(newPhoneNumberE164, OtpPurpose, cancellationToken);
        return true;
    }

    public async Task<bool> ConfirmAsync(
        Guid accountId,
        string newPhoneNumberE164,
        string currentPhoneCode,
        string newPhoneCode,
        CancellationToken cancellationToken)
    {
        if (!IsValidPhone(newPhoneNumberE164) ||
            !IsValidCode(currentPhoneCode) ||
            !IsValidCode(newPhoneCode))
            return false;

        var account = await accountRepository.GetByIdAsync(accountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active ||
            string.Equals(account.PhoneNumberE164, newPhoneNumberE164, StringComparison.Ordinal))
            return false;

        if (await accountRepository.ExistsByPhoneNumberAsync(newPhoneNumberE164, cancellationToken))
            return false;

        // Verify the destination first; no account or session state changes unless both codes pass.
        if (!await oneTimePasswordService.VerifyCodeAsync(
                newPhoneNumberE164, newPhoneCode, OtpPurpose, cancellationToken))
            return false;

        if (!await oneTimePasswordService.VerifyCodeAsync(
                account.PhoneNumberE164, currentPhoneCode, OtpPurpose, cancellationToken))
            return false;

        return await accountRepository.ChangePhoneNumberAndRevokeSessionsAsync(
            accountId, newPhoneNumberE164, timeProvider.GetUtcNow(), cancellationToken);
    }

    private static void ValidateNewPhone(string phoneNumberE164)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);
        if (!IsValidPhone(phoneNumberE164))
            throw new ArgumentException("Enter a valid Iranian mobile number in E.164 format.", nameof(phoneNumberE164));
    }

    private static bool IsValidPhone(string value) =>
        IranianMobilePattern.IsMatch(value);

    private static bool IsValidCode(string value) =>
        !string.IsNullOrWhiteSpace(value) && OtpPattern.IsMatch(value);
}
