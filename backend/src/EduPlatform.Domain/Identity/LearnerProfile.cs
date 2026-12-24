namespace EduPlatform.Domain.Identity;

/// <summary>
/// Represents a learner identity owned by an account. The profile ID remains stable
/// when the learner advances through school grades.
/// </summary>
public sealed class LearnerProfile
{
    private LearnerProfile() { }

    private LearnerProfile(
        Guid id,
        Guid ownerAccountId,
        string displayName,
        int gradeLevel,
        DateTimeOffset createdAt)
    {
        Id = id;
        OwnerAccountId = ownerAccountId;
        DisplayName = displayName;
        GradeLevel = gradeLevel;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid OwnerAccountId { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public int GradeLevel { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static LearnerProfile Create(
        Guid ownerAccountId,
        string displayName,
        int gradeLevel,
        DateTimeOffset now)
    {
        if (ownerAccountId == Guid.Empty)
            throw new ArgumentException("An owning account is required.", nameof(ownerAccountId));

        return new LearnerProfile(
            Guid.NewGuid(),
            ownerAccountId,
            ValidateDisplayName(displayName),
            ValidateGradeLevel(gradeLevel),
            now);
    }

    public void UpdateDisplayName(string displayName, DateTimeOffset now)
    {
        DisplayName = ValidateDisplayName(displayName);
        UpdatedAt = now;
    }

    /// <summary>Changes the learner's current grade without replacing the profile identity.</summary>
    public void UpdateGradeLevel(int gradeLevel, DateTimeOffset now)
    {
        GradeLevel = ValidateGradeLevel(gradeLevel);
        UpdatedAt = now;
    }

    private static string ValidateDisplayName(string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var value = displayName.Trim();
        if (value.Length > 80)
            throw new ArgumentException("Learner name cannot exceed 80 characters.", nameof(displayName));
        return value;
    }

    private static int ValidateGradeLevel(int gradeLevel)
    {
        if (gradeLevel is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(gradeLevel), "Grade level must be between 1 and 12.");
        return gradeLevel;
    }
}
