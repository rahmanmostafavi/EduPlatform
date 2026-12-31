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
        // Only compensate after the current-phone challenge was successfully issued by
        // this request. A throttle on the first call may refer to another in-flight request.
        var currentPhoneCodeIssued = false;
        try
        {
            await oneTimePasswordService.RequestCodeAsync(account.PhoneNumberE164, OtpPurpose, cancellationToken);
            currentPhoneCodeIssued = true;
            await oneTimePasswordService.RequestCodeAsync(newPhoneNumberE164, OtpPurpose, cancellationToken);
            return true;
        }
        catch
        {
            // The failed second issuance either self-invalidates on delivery failure
            // or was throttled before creating a challenge. Do not invalidate the
            // proposed phone's latest challenge: it may belong to another request.
            if (currentPhoneCodeIssued)
                await TryInvalidateChallengeAsync(account.PhoneNumberE164);
            throw;
        }
    }

    private async Task TryInvalidateChallengeAsync(string phoneNumberE164)
    {
        try
        {
            await oneTimePasswordService.InvalidateCodeAsync(
                phoneNumberE164, OtpPurpose, CancellationToken.None);
        }
        catch
        {
            // Preserve the original delivery/throttling exception. The pair
            // verification requirement remains fail-closed if cleanup is unavailable.
        }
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

        // The repository opens one SQL transaction for OTP consumption, phone update,
        // session revocation, and audit persistence. A failure rolls back all four.
        return await accountRepository.ChangePhoneNumberAndRevokeSessionsAsync(
            accountId,
            account.PhoneNumberE164,
            newPhoneNumberE164,
            timeProvider.GetUtcNow(),
            token => oneTimePasswordService.VerifyCodesAsync(
                account.PhoneNumberE164,
                currentPhoneCode,
                newPhoneNumberE164,
                newPhoneCode,
                OtpPurpose,
                token),
            cancellationToken);
    }

    private static void ValidateNewPhone(string phoneNumberE164)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);
        if (!IsValidPhone(phoneNumberE164))
            throw new ArgumentException("Enter a valid Iranian mobile number in E.164 format.", nameof(phoneNumberE164));
    }

    private static bool IsValidPhone(string? value) =>
        !string.IsNullOrWhiteSpace(value) && IranianMobilePattern.IsMatch(value);

    private static bool IsValidCode(string? value) =>
        !string.IsNullOrWhiteSpace(value) && OtpPattern.IsMatch(value);
}
