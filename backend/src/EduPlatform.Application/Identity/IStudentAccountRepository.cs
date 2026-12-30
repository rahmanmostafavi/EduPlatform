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

    /// <summary>Atomically changes an active account's phone and revokes all its active sessions.</summary>
    Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(
        Guid accountId,
        string newPhoneNumberE164,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken);
}
