namespace EduPlatform.Domain.Identity;

public sealed class ConsumedStudentRefreshToken
{
    private ConsumedStudentRefreshToken() { }
    public ConsumedStudentRefreshToken(string tokenHash, Guid sessionId, Guid tokenFamilyId, Guid studentAccountId,
        DateTimeOffset consumedAt, DateTimeOffset expiresAt, Guid? refreshRequestId = null,
        byte[]? recoveryCiphertext = null, byte[]? recoveryNonce = null, byte[]? recoveryTag = null,
        string? recoveryKeyId = null, DateTimeOffset? recoveryExpiresAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        if (tokenHash.Length != 64) throw new ArgumentException("Token hash must be a SHA-256 hex digest.", nameof(tokenHash));
        if (sessionId == Guid.Empty || tokenFamilyId == Guid.Empty || studentAccountId == Guid.Empty) throw new ArgumentException("Identifiers are required.");
        if (expiresAt <= consumedAt) throw new ArgumentOutOfRangeException(nameof(expiresAt));
        var any = refreshRequestId is not null || recoveryCiphertext is not null || recoveryNonce is not null ||
            recoveryTag is not null || recoveryKeyId is not null || recoveryExpiresAt is not null;
        if (any && (refreshRequestId is null || refreshRequestId == Guid.Empty || recoveryCiphertext is not { Length: > 0 } ||
            recoveryNonce is not { Length: 12 } || recoveryTag is not { Length: 16 } ||
            string.IsNullOrWhiteSpace(recoveryKeyId) || recoveryKeyId.Length > 100 ||
            recoveryExpiresAt is null || recoveryExpiresAt <= consumedAt))
            throw new ArgumentException("Refresh recovery metadata must be complete and valid.");
        TokenHash = tokenHash; SessionId = sessionId; TokenFamilyId = tokenFamilyId;
        StudentAccountId = studentAccountId; ConsumedAt = consumedAt; ExpiresAt = expiresAt;
        RefreshRequestId = refreshRequestId; RecoveryCiphertext = recoveryCiphertext;
        RecoveryNonce = recoveryNonce; RecoveryTag = recoveryTag; RecoveryKeyId = recoveryKeyId;
        RecoveryExpiresAt = recoveryExpiresAt;
    }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid SessionId { get; private set; }
    public Guid TokenFamilyId { get; private set; }
    public Guid StudentAccountId { get; private set; }
    public DateTimeOffset ConsumedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public Guid? RefreshRequestId { get; private set; }
    public byte[]? RecoveryCiphertext { get; private set; }
    public byte[]? RecoveryNonce { get; private set; }
    public byte[]? RecoveryTag { get; private set; }
    public string? RecoveryKeyId { get; private set; }
    public DateTimeOffset? RecoveryExpiresAt { get; private set; }
}