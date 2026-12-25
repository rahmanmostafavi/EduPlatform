using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Persistence port for independently provisioned teacher accounts.</summary>
public interface ITeacherAccountRepository
{
    Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken);
    Task AddAsync(TeacherAccount account, CancellationToken cancellationToken);
    Task<TeacherAccount?> GetByIdAsync(Guid teacherProfileId, CancellationToken cancellationToken);
    Task<TeacherAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
