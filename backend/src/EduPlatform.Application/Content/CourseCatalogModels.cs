namespace EduPlatform.Application.Content;

public sealed record CourseCatalogQuery(
    string? Search,
    string? SubjectCode,
    int? GradeLevel,
    int Page,
    int PageSize);

public sealed record CourseCatalogItem(
    Guid CourseId,
    Guid VersionId,
    string Title,
    string Description,
    string SubjectCode,
    int GradeLevel,
    DateTimeOffset PublishedAt,
    string? TeacherDisplayName = null);

public sealed record CourseCatalogPage(
    IReadOnlyList<CourseCatalogItem> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages);
