using EduPlatform.Domain.Content;

namespace EduPlatform.Application.Content;

/// <summary>Persistence port for the versioned course aggregate.</summary>
public interface ICourseRepository
{
    Task AddAsync(Course course, CancellationToken cancellationToken);
    Task<Course?> GetByIdAsync(Guid courseId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
