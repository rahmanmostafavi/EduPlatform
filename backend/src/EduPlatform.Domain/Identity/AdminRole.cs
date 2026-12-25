using System.Text.RegularExpressions;

namespace EduPlatform.Domain.Identity;

/// <summary>A named administrator role. Permissions are granted separately.</summary>
public sealed class AdminRole
{
    private static readonly Regex NamePattern = new("^[A-Za-z][A-Za-z0-9_-]{2,63}$", RegexOptions.CultureInvariant);
    private AdminRole() { }

    private AdminRole(Guid id, string name, string normalizedName, string description, bool isSystem, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        NormalizedName = normalizedName;
        Description = description;
        IsSystem = isSystem;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public bool IsSystem { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static AdminRole Create(string name, string description, bool isSystem, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        var normalized = name.Trim();
        if (!NamePattern.IsMatch(normalized)) throw new ArgumentException("Role name must be 3-64 safe characters.", nameof(name));
        if (description.Length > 500) throw new ArgumentOutOfRangeException(nameof(description));
        return new AdminRole(Guid.NewGuid(), normalized, normalized.ToUpperInvariant(), description.Trim(), isSystem, now);
    }
}
