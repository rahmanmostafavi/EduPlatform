namespace EduPlatform.Domain.Content;

public sealed class CourseSection
{
    private readonly List<CourseLesson> _lessons = [];

    private CourseSection(Guid id, string title, int sortOrder, DateTimeOffset createdAt)
    {
        Id = id;
        Title = title;
        SortOrder = sortOrder;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }
    public string Title { get; }
    public int SortOrder { get; }
    public DateTimeOffset CreatedAt { get; }
    public IReadOnlyCollection<CourseLesson> Lessons => _lessons.AsReadOnly();

    internal static CourseSection Create(Guid id, string title, int sortOrder, DateTimeOffset now) =>
        new(id, title, sortOrder, now);

    internal void AddLesson(
        string title,
        LessonContentKind contentKind,
        string? textContent,
        string? assetReference,
        int sortOrder,
        DateTimeOffset now)
    {
        if (sortOrder < 0 || _lessons.Any(lesson => lesson.SortOrder == sortOrder))
            throw new InvalidOperationException("Lesson order must be unique and non-negative.");

        _lessons.Add(CourseLesson.Create(
            Guid.NewGuid(), title, contentKind, textContent, assetReference, sortOrder, now));
    }
}
