namespace EduPlatform.Domain.Identity;

/// <summary>Short-lived encrypted recovery payload for an administrator MFA replacement.</summary>
public sealed class AdminMfaRecoveryResult
{
    private AdminMfaRecoveryResult() { }

    private AdminMfaRecoveryResult(
        Guid id, Guid adminAccountId, string handleHash, byte[] ciphertext,
        byte[] nonce, byte[] tag, string keyId, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = id;
        AdminAccountId = adminAccountId;
        HandleHash = handleHash;
        Ciphertext = ciphertext;
        Nonce = nonce;
        Tag = tag;
        KeyId = keyId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }
    public Guid AdminAccountId { get; private set; }
    public string HandleHash { get; private set; } = string.Empty;
    public byte[] Ciphertext { get; private set; } = [];
    public byte[] Nonce { get; private set; } = [];
    public byte[] Tag { get; private set; } = [];
    public string KeyId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public static AdminMfaRecoveryResult Create(
        Guid id, Guid adminAccountId, string handleHash, byte[] ciphertext,
        byte[] nonce, byte[] tag, string keyId, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        if (id == Guid.Empty || adminAccountId == Guid.Empty) throw new ArgumentException("Result and administrator IDs are required.");
        if (handleHash.Length != 64 || !handleHash.All(Uri.IsHexDigit)) throw new ArgumentException("A SHA-256 handle hash is required.", nameof(handleHash));
        if (ciphertext.Length == 0 || nonce.Length != 12 || tag.Length != 16) throw new ArgumentException("Invalid AES-GCM payload.");
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        if (keyId.Length > 100 || expiresAt <= createdAt) throw new ArgumentException("Invalid recovery result lifetime or key ID.");
        return new AdminMfaRecoveryResult(id, adminAccountId, handleHash, ciphertext, nonce, tag, keyId, createdAt, expiresAt);
    }
}
