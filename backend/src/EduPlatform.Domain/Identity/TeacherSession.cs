namespace EduPlatform.Domain.Identity;

/// <summary>Persistent server-side teacher session; only a SHA-256 hash of the refresh token is stored.</summary>
public sealed class TeacherSession
{
    private TeacherSession() { }

    private TeacherSession(
        Guid id,
        Guid teacherAccountId,
        Guid tokenFamilyId,
        string refreshTokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset refreshTokenExpiresAt,
        string? deviceLabel)
    {
        Id = id;
        TeacherAccountId = teacherAccountId;
        TokenFamilyId = tokenFamilyId;
        RefreshTokenHash = refreshTokenHash;
        CreatedAt = createdAt;
        LastActivityAt = createdAt;
        RefreshTokenExpiresAt = refreshTokenExpiresAt;
        DeviceLabel = deviceLabel;
    }

    public Guid Id { get; private set; }
    public Guid TeacherAccountId { get; private set; }
    public Guid TokenFamilyId { get; private set; }
    public string RefreshTokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastActivityAt { get; private set; }
    public DateTimeOffset RefreshTokenExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? DeviceLabel { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static TeacherSession Create(
        Guid teacherAccountId,
        string refreshTokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset refreshTokenExpiresAt,
        string? deviceLabel = null)
    {
        if (teacherAccountId == Guid.Empty) throw new ArgumentException("Teacher account id is required.", nameof(teacherAccountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshTokenHash);
        if (refreshTokenHash.Length != 64) throw new ArgumentException("Refresh-token hash must be a SHA-256 hex digest.", nameof(refreshTokenHash));
        if (refreshTokenExpiresAt <= createdAt) throw new ArgumentOutOfRangeException(nameof(refreshTokenExpiresAt));
        if (deviceLabel?.Length > 120) throw new ArgumentOutOfRangeException(nameof(deviceLabel));

        return new TeacherSession(Guid.NewGuid(), teacherAccountId, Guid.NewGuid(), refreshTokenHash,
            createdAt, refreshTokenExpiresAt, deviceLabel);
    }

    public bool IsUsable(DateTimeOffset now, TimeSpan inactivityLimit) =>
        RevokedAt is null && RefreshTokenExpiresAt > now && LastActivityAt + inactivityLimit > now;

    public void RotateRefreshToken(string currentHash, string replacementHash, DateTimeOffset now, TimeSpan inactivityLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(replacementHash);
        if (!IsUsable(now, inactivityLimit)) throw new InvalidOperationException("Session is no longer usable.");
        if (!string.Equals(RefreshTokenHash, currentHash, StringComparison.Ordinal))
            throw new InvalidOperationException("Refresh token does not match the active session.");
        if (replacementHash.Length != 64) throw new ArgumentException("Refresh-token hash must be a SHA-256 hex digest.", nameof(replacementHash));
        if (replacementHash == currentHash) throw new ArgumentException("Refresh token must rotate to a new value.", nameof(replacementHash));

        RefreshTokenHash = replacementHash;
        LastActivityAt = now;
    }

    public void Revoke(DateTimeOffset now)
    {
        RevokedAt ??= now;
    }
}
