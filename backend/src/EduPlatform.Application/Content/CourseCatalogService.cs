namespace EduPlatform.Application.Content;

/// <summary>Provides a bounded, student-facing view of currently published courses.</summary>
public sealed class CourseCatalogService(ICourseCatalogRepository catalog)
{
    public async Task<CourseCatalogPage> GetPublishedCoursesAsync(
        CourseCatalogQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Page is < 1 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(query), "Page must be between 1 and 10000.");
        if (query.PageSize is < 1 or > 50)
            throw new ArgumentOutOfRangeException(nameof(query), "Page size must be between 1 and 50.");
        if (query.GradeLevel is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(query), "Grade level must be between 1 and 12.");

        var search = NormalizeSearch(query.Search);
        var subjectCode = Normalize(query.SubjectCode)?.ToUpperInvariant();
        var skip = checked((query.Page - 1) * query.PageSize);

        var (items, totalItems) = await catalog.GetPublishedPageAsync(
            search, subjectCode, query.GradeLevel, skip, query.PageSize, cancellationToken);

        var totalPages = totalItems == 0
            ? 0
            : (int)Math.Ceiling(totalItems / (double)query.PageSize);

        return new CourseCatalogPage(items, query.Page, query.PageSize, totalItems, totalPages);
    }

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return string.Join(' ', value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
    private static string? NormalizeSearch(string? value)
    {
        var normalized = Normalize(value);
        return normalized is null
            ? null
            : normalized
                .Replace('ي', 'ی')
                .Replace('ى', 'ی')
                .Replace('ك', 'ک')
                .ToUpperInvariant();
    }

}
