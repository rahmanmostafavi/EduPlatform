namespace EduPlatform.Domain.Identity;

/// <summary>Hash-only record of a consumed teacher refresh token, used to detect replay.</summary>
public sealed class ConsumedTeacherRefreshToken
{
    private ConsumedTeacherRefreshToken() { }

    public ConsumedTeacherRefreshToken(string tokenHash, Guid sessionId, Guid tokenFamilyId, Guid teacherAccountId, DateTimeOffset consumedAt, DateTimeOffset expiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        if (tokenHash.Length != 64) throw new ArgumentException("Token hash must be a SHA-256 hex digest.", nameof(tokenHash));
        if (sessionId == Guid.Empty || tokenFamilyId == Guid.Empty || teacherAccountId == Guid.Empty) throw new ArgumentException("Identifiers are required.");
        if (expiresAt <= consumedAt) throw new ArgumentOutOfRangeException(nameof(expiresAt));
        TokenHash = tokenHash;
        SessionId = sessionId;
        TokenFamilyId = tokenFamilyId;
        TeacherAccountId = teacherAccountId;
        ConsumedAt = consumedAt;
        ExpiresAt = expiresAt;
    }

    public string TokenHash { get; private set; } = string.Empty;
    public Guid SessionId { get; private set; }
    public Guid TokenFamilyId { get; private set; }
    public Guid TeacherAccountId { get; private set; }
    public DateTimeOffset ConsumedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
}
