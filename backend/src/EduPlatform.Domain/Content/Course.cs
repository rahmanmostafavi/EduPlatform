using EduPlatform.Domain.Identity;

namespace EduPlatform.Domain.Content;

/// <summary>
/// Aggregate root for a teacher-owned course and its reviewed content versions.
/// Published versions are immutable and remain addressable for historical entitlements.
/// </summary>
public sealed class Course
{
    private readonly List<CourseVersion> _versions = [];

    private Course() { }

    private Course(
        Guid id,
        Guid ownerTeacherId,
        string subjectCode,
        int gradeLevel,
        DateTimeOffset createdAt,
        CourseVersion initialVersion)
    {
        Id = id;
        OwnerTeacherId = ownerTeacherId;
        SubjectCode = subjectCode;
        GradeLevel = gradeLevel;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        _versions.Add(initialVersion);
    }

    public Guid Id { get; private set; }
    public Guid OwnerTeacherId { get; private set; }
    public TeacherProfile TeacherProfile { get; private set; } = null!;
    public string SubjectCode { get; private set; } = null!;
    public int GradeLevel { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid? CurrentPublishedVersionId { get; private set; }
    public bool IsArchived { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    public IReadOnlyCollection<CourseVersion> Versions => _versions.AsReadOnly();

    public static Course Create(
        Guid ownerTeacherId,
        string subjectCode,
        int gradeLevel,
        string title,
        string description,
        DateTimeOffset now)
    {
        if (ownerTeacherId == Guid.Empty)
            throw new ArgumentException("A course owner is required.", nameof(ownerTeacherId));

        ValidateSubjectCode(subjectCode);
        ValidateGrade(gradeLevel);
        var version = CourseVersion.Create(Guid.NewGuid(), 1, subjectCode.Trim(), gradeLevel, title, description, now);
        return new Course(Guid.NewGuid(), ownerTeacherId, subjectCode.Trim(), gradeLevel, now, version);
    }

    public CourseVersion GetVersion(Guid versionId) =>
        _versions.SingleOrDefault(version => version.Id == versionId)
        ?? throw new KeyNotFoundException("Course version was not found.");

    public CourseVersion GetCurrentPublishedVersion() =>
        CurrentPublishedVersionId is Guid id
            ? GetVersion(id)
            : throw new InvalidOperationException("The course has no published version.");

    public CourseVersion CreateRevision(DateTimeOffset now)
    {
        EnsureNotArchived();
        var current = GetCurrentPublishedVersion();
        var nextNumber = _versions.Max(version => version.VersionNumber) + 1;
        var revision = current.CloneAsDraft(Guid.NewGuid(), nextNumber, now);
        _versions.Add(revision);
        UpdatedAt = now;
        return revision;
    }

    public void UpdateDraftClassification(Guid versionId, string subjectCode, int gradeLevel, DateTimeOffset now)
    {
        EnsureNotArchived();
        GetVersion(versionId).UpdateClassification(subjectCode, gradeLevel, now);
        UpdatedAt = now;
    }

    public void SubmitVersion(Guid versionId, DateTimeOffset now)
    {
        EnsureNotArchived();
        GetVersion(versionId).Submit(now);
        UpdatedAt = now;
    }

    public void ApproveVersion(Guid versionId, Guid reviewerId, DateTimeOffset now)
    {
        EnsureNotArchived();
        if (reviewerId == Guid.Empty)
            throw new ArgumentException("A reviewer is required.", nameof(reviewerId));

        var version = GetVersion(versionId);
        version.Approve(reviewerId, now);
        SubjectCode = version.SubjectCode;
        GradeLevel = version.GradeLevel;
        CurrentPublishedVersionId = version.Id;
        UpdatedAt = now;
    }

    public void RejectVersion(Guid versionId, Guid reviewerId, string reason, DateTimeOffset now)
    {
        EnsureNotArchived();
        if (reviewerId == Guid.Empty)
            throw new ArgumentException("A reviewer is required.", nameof(reviewerId));

        GetVersion(versionId).Reject(reviewerId, reason, now);
        UpdatedAt = now;
    }

    public void RequestChanges(Guid versionId, Guid reviewerId, string feedback, DateTimeOffset now)
    {
        EnsureNotArchived();
        if (reviewerId == Guid.Empty)
            throw new ArgumentException("A reviewer is required.", nameof(reviewerId));

        GetVersion(versionId).RequestChanges(reviewerId, feedback, now);
        UpdatedAt = now;
    }

    public void Archive(DateTimeOffset now)
    {
        if (IsArchived) return;
        IsArchived = true;
        ArchivedAt = now;
        UpdatedAt = now;
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
            throw new InvalidOperationException("An archived course cannot be changed.");
    }

    private static void ValidateSubjectCode(string subjectCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectCode);
        if (subjectCode.Trim().Length > 80)
            throw new ArgumentException("Subject code cannot exceed 80 characters.", nameof(subjectCode));
    }

    private static void ValidateGrade(int gradeLevel)
    {
        if (gradeLevel is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(gradeLevel), "Grade level must be between 1 and 12.");
    }
}
