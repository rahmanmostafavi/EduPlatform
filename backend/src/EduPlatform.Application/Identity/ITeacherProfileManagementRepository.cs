using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

public interface ITeacherProfileManagementRepository
{
    Task<TeacherProfile?> GetByIdAsync(Guid teacherId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
