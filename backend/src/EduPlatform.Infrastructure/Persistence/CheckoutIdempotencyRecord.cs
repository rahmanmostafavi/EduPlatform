namespace EduPlatform.Infrastructure.Persistence;

/// <summary>
/// Durable tombstone for a checkout idempotency key. Expired rows are intentionally retained
/// until a separately approved retention policy permits safe cleanup.
/// </summary>
public sealed class CheckoutIdempotencyRecord
{
    private CheckoutIdempotencyRecord() { }

    public CheckoutIdempotencyRecord(
        byte[] keyHash,
        Guid studentAccountId,
        Guid courseId,
        byte[] requestFingerprint,
        Guid purchaseId,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        KeyHash = keyHash;
        StudentAccountId = studentAccountId;
        CourseId = courseId;
        RequestFingerprint = requestFingerprint;
        PurchaseId = purchaseId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public byte[] KeyHash { get; private set; } = null!;
    public Guid StudentAccountId { get; private set; }
    public Guid CourseId { get; private set; }
    public byte[] RequestFingerprint { get; private set; } = null!;
    public Guid PurchaseId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
}
