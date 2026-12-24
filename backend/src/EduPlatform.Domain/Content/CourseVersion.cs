namespace EduPlatform.Domain.Content;

/// <summary>A reviewable, versioned snapshot of a course's learning structure.</summary>
public sealed class CourseVersion
{
    private readonly List<CourseSection> _sections = [];

    private CourseVersion() { }

    private CourseVersion(
        Guid id,
        int versionNumber,
        string subjectCode,
        int gradeLevel,
        string title,
        string description,
        DateTimeOffset createdAt)
    {
        Id = id;
        VersionNumber = versionNumber;
        SubjectCode = ValidateSubjectCode(subjectCode);
        GradeLevel = ValidateGrade(gradeLevel);
        Title = ValidateTitle(title);
        Description = ValidateDescription(description);
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        Status = CourseVersionStatus.Draft;
    }

    public Guid Id { get; private set; }
    public int VersionNumber { get; private set; }
    public string SubjectCode { get; private set; } = null!;
    public int GradeLevel { get; private set; }
    public string Title { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public CourseVersionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public Guid? ReviewerId { get; private set; }
    public string? ReviewFeedback { get; private set; }
    public IReadOnlyCollection<CourseSection> Sections => _sections.AsReadOnly();

    internal static CourseVersion Create(
        Guid id,
        int versionNumber,
        string subjectCode,
        int gradeLevel,
        string title,
        string description,
        DateTimeOffset now)
    {
        if (id == Guid.Empty) throw new ArgumentException("Version ID is required.", nameof(id));
        if (versionNumber <= 0) throw new ArgumentOutOfRangeException(nameof(versionNumber));
        return new CourseVersion(id, versionNumber, subjectCode, gradeLevel, title, description, now);
    }

    public void UpdateClassification(string subjectCode, int gradeLevel, DateTimeOffset now)
    {
        EnsureDraft();
        SubjectCode = ValidateSubjectCode(subjectCode);
        GradeLevel = ValidateGrade(gradeLevel);
        UpdatedAt = now;
    }

    public void UpdateMetadata(string title, string description, DateTimeOffset now)
    {
        EnsureDraft();
        Title = ValidateTitle(title);
        Description = ValidateDescription(description);
        UpdatedAt = now;
    }

    public Guid AddSection(string title, int sortOrder, DateTimeOffset now)
    {
        EnsureDraft();
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Trim().Length > 160)
            throw new ArgumentException("Section title cannot exceed 160 characters.", nameof(title));
        if (sortOrder < 0 || _sections.Any(section => section.SortOrder == sortOrder))
            throw new InvalidOperationException("Section order must be unique and non-negative.");

        var section = CourseSection.Create(Guid.NewGuid(), title.Trim(), sortOrder, now);
        _sections.Add(section);
        UpdatedAt = now;
        return section.Id;
    }

    public Guid AddLesson(
        Guid sectionId,
        string title,
        LessonContentKind contentKind,
        string? textContent,
        string? assetReference,
        int sortOrder,
        DateTimeOffset now)
    {
        EnsureDraft();
        var section = _sections.SingleOrDefault(item => item.Id == sectionId)
            ?? throw new KeyNotFoundException("Course section was not found.");
        section.AddLesson(title, contentKind, textContent, assetReference, sortOrder, now);
        UpdatedAt = now;
        return section.Lessons.Single(lesson => lesson.SortOrder == sortOrder).Id;
    }

    public void Submit(DateTimeOffset now)
    {
        EnsureDraft();
        if (_sections.Count == 0 || _sections.All(section => section.Lessons.Count == 0))
            throw new InvalidOperationException("A course must contain at least one lesson before submission.");

        Status = CourseVersionStatus.Submitted;
        SubmittedAt = now;
        UpdatedAt = now;
        ReviewFeedback = null;
        ReviewerId = null;
        ReviewedAt = null;
    }

    internal void Approve(Guid reviewerId, DateTimeOffset now)
    {
        EnsureStatus(CourseVersionStatus.Submitted);
        Status = CourseVersionStatus.Published;
        ReviewerId = reviewerId;
        ReviewedAt = now;
        ReviewFeedback = null;
        UpdatedAt = now;
    }

    internal void Reject(Guid reviewerId, string reason, DateTimeOffset now)
    {
        EnsureStatus(CourseVersionStatus.Submitted);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Status = CourseVersionStatus.Rejected;
        ReviewerId = reviewerId;
        ReviewedAt = now;
        ReviewFeedback = ValidateFeedback(reason);
        UpdatedAt = now;
    }

    internal void RequestChanges(Guid reviewerId, string feedback, DateTimeOffset now)
    {
        EnsureStatus(CourseVersionStatus.Submitted);
        ArgumentException.ThrowIfNullOrWhiteSpace(feedback);
        Status = CourseVersionStatus.Draft;
        ReviewerId = reviewerId;
        ReviewedAt = now;
        ReviewFeedback = ValidateFeedback(feedback);
        UpdatedAt = now;
    }

    internal CourseVersion CloneAsDraft(Guid newId, int newVersionNumber, DateTimeOffset now)
    {
        var clone = Create(newId, newVersionNumber, SubjectCode, GradeLevel, Title, Description, now);
        foreach (var section in _sections.OrderBy(item => item.SortOrder))
        {
            var newSectionId = clone.AddSection(section.Title, section.SortOrder, now);
            foreach (var lesson in section.Lessons.OrderBy(item => item.SortOrder))
            {
                clone.AddLesson(
                    newSectionId,
                    lesson.Title,
                    lesson.ContentKind,
                    lesson.TextContent,
                    lesson.AssetReference,
                    lesson.SortOrder,
                    now);
            }
        }
        return clone;
    }

    private void EnsureDraft()
    {
        if (Status != CourseVersionStatus.Draft)
            throw new InvalidOperationException("Only draft course versions can be edited.");
    }

    private void EnsureStatus(CourseVersionStatus expected)
    {
        if (Status != expected)
            throw new InvalidOperationException($"Course version must be in {expected} state.");
    }

    private static string ValidateSubjectCode(string subjectCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectCode);
        var value = subjectCode.Trim();
        if (value.Length > 80)
            throw new ArgumentException("Subject code cannot exceed 80 characters.", nameof(subjectCode));
        return value;
    }

    private static int ValidateGrade(int gradeLevel)
    {
        if (gradeLevel is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(gradeLevel), "Grade level must be between 1 and 12.");
        return gradeLevel;
    }

    private static string ValidateTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var value = title.Trim();
        if (value.Length > 160)
            throw new ArgumentException("Course title cannot exceed 160 characters.", nameof(title));
        return value;
    }

    private static string ValidateDescription(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        var value = description.Trim();
        if (value.Length > 3000)
            throw new ArgumentException("Course description cannot exceed 3000 characters.", nameof(description));
        return value;
    }

    private static string ValidateFeedback(string feedback)
    {
        var value = feedback.Trim();
        if (value.Length > 2000)
            throw new ArgumentException("Review feedback cannot exceed 2000 characters.", nameof(feedback));
        return value;
    }
}
