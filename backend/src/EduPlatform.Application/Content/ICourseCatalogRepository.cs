namespace EduPlatform.Application.Content;

public interface ICourseCatalogRepository
{
    Task<(IReadOnlyList<CourseCatalogItem> Items, int TotalItems)> GetPublishedPageAsync(
        string? search,
        string? subjectCode,
        int? gradeLevel,
        int skip,
        int take,
        CancellationToken cancellationToken);
}
