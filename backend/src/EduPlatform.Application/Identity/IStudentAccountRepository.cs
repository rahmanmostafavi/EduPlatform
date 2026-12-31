using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Persistence port for student accounts.</summary>
public interface IStudentAccountRepository
{
    Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken);

    Task AddAsync(StudentAccount account, CancellationToken cancellationToken);

    Task<StudentAccount?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken);

    Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken);

    Task UpdateAsync(StudentAccount account, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically consumes the phone-verification OTP, activates the pending account,
    /// and records the security audit event.
    /// </summary>
    Task<bool> VerifyPendingAccountAndConsumeOtpAsync(
        Guid accountId,
        string expectedPhoneNumberE164,
        DateTimeOffset verifiedAt,
        Func<CancellationToken, Task<bool>> verifyOtp,
        CancellationToken cancellationToken) => Task.FromResult(false);


    /// <summary>
    /// Atomically verifies ownership codes, changes an active account's phone,
    /// revokes all active sessions, and writes the security audit event.
    /// </summary>
    Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(
        Guid accountId,
        string expectedCurrentPhoneNumberE164,
        string newPhoneNumberE164,
        DateTimeOffset changedAt,
        Func<CancellationToken, Task<bool>> verifyOwnershipCodes,
        CancellationToken cancellationToken);
}
