using EduPlatform.Application.Content;
using EduPlatform.Domain.Content;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

/// <summary>Queries only the active published version of each non-archived course.</summary>
public sealed class CourseCatalogRepository(EduPlatformDbContext dbContext) : ICourseCatalogRepository
{
    public async Task<(IReadOnlyList<CourseCatalogItem> Items, int TotalItems)> GetPublishedPageAsync(
        string? search,
        string? subjectCode,
        int? gradeLevel,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var published = dbContext.Courses
            .AsNoTracking()
            .Where(course => !course.IsArchived && course.CurrentPublishedVersionId != null)
            .SelectMany(course => course.Versions
                .Where(version =>
                    version.Id == course.CurrentPublishedVersionId &&
                    version.Status == CourseVersionStatus.Published)
                .Select(version => new CourseCatalogItem(
                    course.Id,
                    version.Id,
                    version.Title,
                    version.Description,
                    version.SubjectCode,
                    version.GradeLevel,
                    version.ReviewedAt!.Value,
                    course.TeacherProfile.IsPubliclyVisible ? course.TeacherProfile.DisplayName : null)));

        if (search is not null)
        {
            published = published.Where(item =>
                item.Title.Replace("ي", "ی").Replace("ى", "ی").Replace("ك", "ک")
                    .ToUpper().Contains(search) ||
                item.Description.Replace("ي", "ی").Replace("ى", "ی").Replace("ك", "ک")
                    .ToUpper().Contains(search) ||
                item.SubjectCode.ToUpper().Contains(search) ||
                (item.TeacherDisplayName != null &&
                    item.TeacherDisplayName.Replace("ي", "ی").Replace("ى", "ی").Replace("ك", "ک")
                        .ToUpper().Contains(search)));
        }

        if (subjectCode is not null)
            published = published.Where(item => item.SubjectCode.ToUpper() == subjectCode);

        if (gradeLevel.HasValue)
            published = published.Where(item => item.GradeLevel == gradeLevel.Value);

        var totalItems = await published.CountAsync(cancellationToken);
        var items = await published
            .OrderByDescending(item => item.PublishedAt)
            .ThenBy(item => item.Title)
            .ThenBy(item => item.CourseId)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
