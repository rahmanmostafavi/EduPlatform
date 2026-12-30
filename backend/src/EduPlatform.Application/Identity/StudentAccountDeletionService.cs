using System.Text.RegularExpressions;
using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Purpose-bound OTP flow for permanent student account deactivation.</summary>
public sealed class StudentAccountDeletionService(
    IStudentAccountRepository accounts, IStudentAccountDeletionRepository deletionRepository,
    IOneTimePasswordService otp, TimeProvider timeProvider)
{
    public const string OtpPurpose = "student-account-deletion";
    private static readonly Regex OtpPattern = new("^\\d{6}$", RegexOptions.CultureInvariant);
    public async Task<bool> RequestCodeAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active) return false;
        await otp.RequestCodeAsync(account.PhoneNumberE164, OtpPurpose, cancellationToken);
        return true;
    }
    public async Task<bool> ConfirmAsync(Guid accountId, string code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code) || !OtpPattern.IsMatch(code)) return false;
        var account = await accounts.GetByIdAsync(accountId, cancellationToken);
        if (account is null || account.Status != StudentAccountStatus.Active) return false;
        return await deletionRepository.ConfirmDeletionAsync(accountId, account.PhoneNumberE164, timeProvider.GetUtcNow(),
            token => otp.VerifyCodeAsync(account.PhoneNumberE164, code, OtpPurpose, token), cancellationToken);
    }
}
