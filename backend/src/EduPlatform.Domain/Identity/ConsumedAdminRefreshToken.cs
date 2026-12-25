namespace EduPlatform.Domain.Identity;

/// <summary>Replay-detection history for rotated administrator refresh tokens.</summary>
public sealed class ConsumedAdminRefreshToken
{
    private ConsumedAdminRefreshToken() { }

    public ConsumedAdminRefreshToken(string tokenHash, Guid sessionId, Guid tokenFamilyId,
        Guid adminAccountId, DateTimeOffset consumedAt, DateTimeOffset expiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        if (tokenHash.Length != 64) throw new ArgumentException("Token hash must be SHA-256 hex.", nameof(tokenHash));
        if (sessionId == Guid.Empty || tokenFamilyId == Guid.Empty || adminAccountId == Guid.Empty)
            throw new ArgumentException("Session, token family, and administrator identifiers are required.");
        Id = Guid.NewGuid();
        TokenHash = tokenHash;
        SessionId = sessionId;
        TokenFamilyId = tokenFamilyId;
        AdminAccountId = adminAccountId;
        ConsumedAt = consumedAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid SessionId { get; private set; }
    public Guid TokenFamilyId { get; private set; }
    public Guid AdminAccountId { get; private set; }
    public DateTimeOffset ConsumedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
}
