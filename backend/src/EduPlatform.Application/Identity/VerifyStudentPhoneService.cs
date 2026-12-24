using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Verifies an OTP and activates the pending student account.</summary>
public sealed class VerifyStudentPhoneService(
    IStudentAccountRepository accountRepository,
    IOneTimePasswordService oneTimePasswordService)
{
    public async Task<bool> VerifyAsync(
        string phoneNumberE164,
        string code,
        CancellationToken cancellationToken)
    {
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
