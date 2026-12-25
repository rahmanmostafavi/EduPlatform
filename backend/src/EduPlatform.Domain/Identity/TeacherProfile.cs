namespace EduPlatform.Domain.Identity;

/// <summary>
/// Public-facing teacher profile. Its ID is the stable teacher identifier referenced by courses.
/// Authentication credentials are deliberately managed separately from this profile.
/// </summary>
public sealed class TeacherProfile
{
    private TeacherProfile() { }

    private TeacherProfile(Guid id, string displayName, DateTimeOffset now)
    {
        Id = id;
        DisplayName = displayName;
        CreatedAt = now;
        UpdatedAt = now;
        IsPubliclyVisible = false;
    }

    public Guid Id { get; private set; }
    public string? DisplayName { get; private set; }
    public string? Bio { get; private set; }
    public string? AvatarReference { get; private set; }
    public bool IsPubliclyVisible { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static TeacherProfile Create(Guid id, string displayName, DateTimeOffset now)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("A teacher identifier is required.", nameof(id));

        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var normalizedName = displayName.Trim();
        if (normalizedName.Length > 120)
            throw new ArgumentException("Teacher display name cannot exceed 120 characters.", nameof(displayName));

        return new TeacherProfile(id, normalizedName, now);
    }

    public void UpdatePublicDetails(string displayName, string? bio, string? avatarReference, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var normalizedName = displayName.Trim();
        if (normalizedName.Length > 120)
            throw new ArgumentException("Teacher display name cannot exceed 120 characters.", nameof(displayName));
        if (bio?.Length > 2000)
            throw new ArgumentException("Teacher bio cannot exceed 2000 characters.", nameof(bio));
        if (avatarReference?.Length > 500)
            throw new ArgumentException("Teacher avatar reference cannot exceed 500 characters.", nameof(avatarReference));

        DisplayName = normalizedName;
        Bio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim();
        AvatarReference = string.IsNullOrWhiteSpace(avatarReference) ? null : avatarReference.Trim();
        UpdatedAt = now;
    }

    public void SetPublicVisibility(bool isVisible, DateTimeOffset now)
    {
        if (isVisible && string.IsNullOrWhiteSpace(DisplayName))
            throw new InvalidOperationException("A teacher must have a display name before the profile can be public.");

        IsPubliclyVisible = isVisible;
        UpdatedAt = now;
    }
}
