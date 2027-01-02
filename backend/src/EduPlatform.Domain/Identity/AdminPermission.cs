using System.Text.RegularExpressions;

namespace EduPlatform.Domain.Identity;

/// <summary>Stable permission identifier used by administrator authorization policies.</summary>
public sealed class AdminPermission
{
    private static readonly Regex CodePattern = new("^[a-z][a-z0-9]*(?:[.:_-][a-z0-9]+)*$", RegexOptions.CultureInvariant);
    private AdminPermission() { }

    private AdminPermission(string code, string description, DateTimeOffset createdAt)
    {
        Code = code;
        Description = description;
        CreatedAt = createdAt;
    }

    public string Code { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    public static AdminPermission Create(string code, string description, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        var normalized = code.Trim().ToLowerInvariant();
        if (normalized != "*" && (!CodePattern.IsMatch(normalized) || normalized.Length > 100))
            throw new ArgumentException("Permission code is invalid.", nameof(code));
        if (description.Length > 300) throw new ArgumentOutOfRangeException(nameof(description));
        return new AdminPermission(normalized, description.Trim(), now);
    }
}
