namespace EduPlatform.Domain.Identity;

/// <summary>Rotating refresh-token session for administrator identities.</summary>
public sealed class AdminSession
{
    private AdminSession() { }

    private AdminSession(Guid id, Guid adminAccountId, string refreshTokenHash, DateTimeOffset now,
        DateTimeOffset refreshTokenExpiresAt, string? deviceLabel)
    {
        Id = id;
        AdminAccountId = adminAccountId;
        TokenFamilyId = Guid.NewGuid();
        RefreshTokenHash = refreshTokenHash;
        CreatedAt = now;
        LastActivityAt = now;
        RefreshTokenExpiresAt = refreshTokenExpiresAt;
        DeviceLabel = deviceLabel;
    }

    public Guid Id { get; private set; }
    public Guid AdminAccountId { get; private set; }
    public Guid TokenFamilyId { get; private set; }
    public string RefreshTokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastActivityAt { get; private set; }
    public DateTimeOffset RefreshTokenExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? DeviceLabel { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static AdminSession Create(Guid adminAccountId, string refreshTokenHash, DateTimeOffset now,
        DateTimeOffset refreshTokenExpiresAt, string? deviceLabel)
    {
        if (adminAccountId == Guid.Empty) throw new ArgumentException("Administrator ID is required.", nameof(adminAccountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshTokenHash);
        if (refreshTokenHash.Length != 64) throw new ArgumentException("Refresh-token hash must be SHA-256 hex.", nameof(refreshTokenHash));
        if (refreshTokenExpiresAt <= now) throw new ArgumentOutOfRangeException(nameof(refreshTokenExpiresAt));
        if (deviceLabel?.Length > 120) throw new ArgumentOutOfRangeException(nameof(deviceLabel));
        return new AdminSession(Guid.NewGuid(), adminAccountId, refreshTokenHash, now, refreshTokenExpiresAt, deviceLabel);
    }

    public bool IsUsable(DateTimeOffset now, TimeSpan inactivityLimit) =>
        RevokedAt is null && RefreshTokenExpiresAt > now && LastActivityAt + inactivityLimit > now;

    public void RotateRefreshToken(string expectedCurrentHash, string replacementHash, DateTimeOffset now, TimeSpan inactivityLimit)
    {
        if (!IsUsable(now, inactivityLimit)) throw new InvalidOperationException("Session is not usable.");
        if (!string.Equals(RefreshTokenHash, expectedCurrentHash, StringComparison.Ordinal))
            throw new InvalidOperationException("Refresh token does not match the current session token.");
        if (replacementHash.Length != 64) throw new ArgumentException("Refresh-token hash must be SHA-256 hex.", nameof(replacementHash));
        RefreshTokenHash = replacementHash;
        LastActivityAt = now;
    }

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
