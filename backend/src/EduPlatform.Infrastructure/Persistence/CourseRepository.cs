using EduPlatform.Application.Content;
using EduPlatform.Domain.Content;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>Loads the complete course aggregate for invariant-preserving domain operations.</summary>
public sealed class CourseRepository(EduPlatformDbContext dbContext) : ICourseRepository
{
    public async Task AddAsync(Course course, CancellationToken cancellationToken)
    {
        await dbContext.Courses.AddAsync(course, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<Course?> GetByIdAsync(Guid courseId, CancellationToken cancellationToken) =>
        dbContext.Courses
            .Include(course => course.Versions)
                .ThenInclude(version => version.Sections)
                    .ThenInclude(section => section.Lessons)
            .SingleOrDefaultAsync(course => course.Id == courseId, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
