namespace EduPlatform.Domain.Identity;

/// <summary>Persistent server-side session state. Refresh-token material is represented only by its hash.</summary>
public sealed class StudentSession
{
    private StudentSession() { }

    private StudentSession(
        Guid id,
        Guid studentAccountId,
        Guid tokenFamilyId,
        string refreshTokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset refreshTokenExpiresAt,
        string? deviceLabel)
    {
        Id = id;
        StudentAccountId = studentAccountId;
        TokenFamilyId = tokenFamilyId;
        RefreshTokenHash = refreshTokenHash;
        CreatedAt = createdAt;
        LastActivityAt = createdAt;
        RefreshTokenExpiresAt = refreshTokenExpiresAt;
        DeviceLabel = deviceLabel;
    }

    public Guid Id { get; private set; }
    public Guid StudentAccountId { get; private set; }
    public Guid TokenFamilyId { get; private set; }
    public string RefreshTokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastActivityAt { get; private set; }
    public DateTimeOffset RefreshTokenExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? DeviceLabel { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static StudentSession Create(
        Guid studentAccountId,
        string refreshTokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset refreshTokenExpiresAt,
        string? deviceLabel = null)
    {
        if (studentAccountId == Guid.Empty) throw new ArgumentException("Account id is required.", nameof(studentAccountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshTokenHash);
        if (refreshTokenHash.Length != 64) throw new ArgumentException("Refresh-token hash must be a SHA-256 hex digest.", nameof(refreshTokenHash));
        if (refreshTokenExpiresAt <= createdAt) throw new ArgumentOutOfRangeException(nameof(refreshTokenExpiresAt));
        if (deviceLabel?.Length > 120) throw new ArgumentOutOfRangeException(nameof(deviceLabel));

        return new StudentSession(Guid.NewGuid(), studentAccountId, Guid.NewGuid(), refreshTokenHash,
            createdAt, refreshTokenExpiresAt, deviceLabel);
    }

    public bool IsUsable(DateTimeOffset now, TimeSpan inactivityLimit) =>
        RevokedAt is null && RefreshTokenExpiresAt > now && LastActivityAt + inactivityLimit > now;

    public void RotateRefreshToken(string currentHash, string replacementHash, DateTimeOffset now, TimeSpan inactivityLimit, TimeSpan refreshTokenLifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(replacementHash);
        if (!IsUsable(now, inactivityLimit)) throw new InvalidOperationException("Session is no longer usable.");
        if (!string.Equals(RefreshTokenHash, currentHash, StringComparison.Ordinal))
            throw new InvalidOperationException("Refresh token does not match the active session.");
        if (replacementHash.Length != 64) throw new ArgumentException("Refresh-token hash must be a SHA-256 hex digest.", nameof(replacementHash));
        if (replacementHash == currentHash) throw new ArgumentException("Refresh token must rotate to a new value.", nameof(replacementHash));
        if (refreshTokenLifetime <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(refreshTokenLifetime));

        RefreshTokenHash = replacementHash;
        LastActivityAt = now;
        RefreshTokenExpiresAt = now.Add(refreshTokenLifetime);
    }

    public void Revoke(DateTimeOffset now)
    {
        RevokedAt ??= now;
    }
}
