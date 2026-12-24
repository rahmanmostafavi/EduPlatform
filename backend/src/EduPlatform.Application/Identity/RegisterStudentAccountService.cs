using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Coordinates creation of a pending student account and an OTP request.</summary>
public sealed class RegisterStudentAccountService(
    IStudentAccountRepository accountRepository,
    IOneTimePasswordService oneTimePasswordService,
    TimeProvider timeProvider)
{
    public async Task<StudentRegistrationResult> RegisterAsync(
        string phoneNumberE164,
        CancellationToken cancellationToken)
    {
        var account = StudentAccount.Create(phoneNumberE164, timeProvider.GetUtcNow());

        if (await accountRepository.ExistsByPhoneNumberAsync(phoneNumberE164, cancellationToken))
        {
            throw new InvalidOperationException("An account already exists for this phone number.");
        }

        await accountRepository.AddAsync(account, cancellationToken);
        await oneTimePasswordService.RequestCodeAsync(phoneNumberE164, cancellationToken);

        return new StudentRegistrationResult(account.Id, account.Status);
    }
}
