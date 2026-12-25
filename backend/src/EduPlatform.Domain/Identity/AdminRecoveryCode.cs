namespace EduPlatform.Domain.Identity;

/// <summary>One-time recovery code; only its cryptographic hash is persisted.</summary>
public sealed class AdminRecoveryCode
{
    private AdminRecoveryCode() { }

    private AdminRecoveryCode(Guid id, Guid adminAccountId, string codeHash, DateTimeOffset createdAt)
    {
        Id = id;
        AdminAccountId = adminAccountId;
        CodeHash = codeHash;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid AdminAccountId { get; private set; }
    public string CodeHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    public static AdminRecoveryCode Create(Guid adminAccountId, string codeHash, DateTimeOffset now)
    {
        if (adminAccountId == Guid.Empty) throw new ArgumentException("Administrator ID is required.", nameof(adminAccountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        if (codeHash.Length > 128) throw new ArgumentOutOfRangeException(nameof(codeHash));
        return new AdminRecoveryCode(Guid.NewGuid(), adminAccountId, codeHash, now);
    }

    public bool Consume(DateTimeOffset now)
    {
        if (ConsumedAt is not null) return false;
        ConsumedAt = now;
        return true;
    }
}
