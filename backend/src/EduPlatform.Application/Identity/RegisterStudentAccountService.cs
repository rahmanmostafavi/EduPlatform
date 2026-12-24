using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Creates pending student accounts and issues or reissues OTP codes.</summary>
public sealed class RegisterStudentAccountService(
    IStudentAccountRepository accountRepository,
    IOneTimePasswordService oneTimePasswordService,
    TimeProvider timeProvider)
{
    public async Task<StudentRegistrationResult> RegisterAsync(
        string phoneNumberE164,
        CancellationToken cancellationToken)
    {
        var existingAccount = await accountRepository.GetByPhoneNumberAsync(phoneNumberE164, cancellationToken);
        if (existingAccount is not null)
        {
            if (existingAccount.Status != StudentAccountStatus.PendingVerification)
            {
                throw new DuplicateStudentPhoneException();
            }

            await oneTimePasswordService.RequestCodeAsync(phoneNumberE164, cancellationToken);
            return new StudentRegistrationResult(existingAccount.Id, existingAccount.Status);
        }

        var account = StudentAccount.Create(phoneNumberE164, timeProvider.GetUtcNow());
        await accountRepository.AddAsync(account, cancellationToken);
        await oneTimePasswordService.RequestCodeAsync(phoneNumberE164, cancellationToken);

        return new StudentRegistrationResult(account.Id, account.Status);
    }
}
