namespace EduPlatform.Domain.Content;

public sealed class CourseLesson
{
    private CourseLesson(
        Guid id,
        string title,
        LessonContentKind contentKind,
        string? textContent,
        string? assetReference,
        int sortOrder,
        DateTimeOffset createdAt)
    {
        Id = id;
        Title = title;
        ContentKind = contentKind;
        TextContent = textContent;
        AssetReference = assetReference;
        SortOrder = sortOrder;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }
    public string Title { get; }
    public LessonContentKind ContentKind { get; }
    public string? TextContent { get; }
    public string? AssetReference { get; }
    public int SortOrder { get; }
    public DateTimeOffset CreatedAt { get; }

    internal static CourseLesson Create(
        Guid id,
        string title,
        LessonContentKind contentKind,
        string? textContent,
        string? assetReference,
        int sortOrder,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Trim().Length > 160)
            throw new ArgumentException("Lesson title cannot exceed 160 characters.", nameof(title));
        if (!Enum.IsDefined(contentKind))
            throw new ArgumentOutOfRangeException(nameof(contentKind));
        if (sortOrder < 0)
            throw new ArgumentOutOfRangeException(nameof(sortOrder));

        var normalizedText = string.IsNullOrWhiteSpace(textContent) ? null : textContent.Trim();
        var normalizedAsset = string.IsNullOrWhiteSpace(assetReference) ? null : assetReference.Trim();
        if (contentKind == LessonContentKind.Text && normalizedText is null)
            throw new ArgumentException("Text lessons require text content.", nameof(textContent));
        if (contentKind is LessonContentKind.Video or LessonContentKind.Pdf && normalizedAsset is null)
            throw new ArgumentException("Video and PDF lessons require an asset reference.", nameof(assetReference));
        if (normalizedText?.Length > 100_000)
            throw new ArgumentException("Lesson text cannot exceed 100000 characters.", nameof(textContent));
        if (normalizedAsset?.Length > 500)
            throw new ArgumentException("Asset reference cannot exceed 500 characters.", nameof(assetReference));

        return new CourseLesson(
            id, title.Trim(), contentKind, normalizedText, normalizedAsset, sortOrder, now);
    }
}
