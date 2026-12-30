namespace EduPlatform.Domain.Commerce;

/// <summary>
/// Server-side record of one device-bound offline playback grant.
/// The raw license secret is never persisted; only its SHA-256 hash is stored.
/// </summary>
public sealed class OfflineMediaLicense
{
    public const int MaximumValidityDays = 180;

    private OfflineMediaLicense() { }

    private OfflineMediaLicense(
        Guid id,
        Guid courseEntitlementId,
        Guid studentAccountId,
        string deviceId,
        string licenseTokenHash,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        Id = id;
        CourseEntitlementId = courseEntitlementId;
        StudentAccountId = studentAccountId;
        DeviceId = deviceId;
        LicenseTokenHash = licenseTokenHash;
        IssuedAt = issuedAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }
    public Guid CourseEntitlementId { get; private set; }
    public Guid StudentAccountId { get; private set; }
    public string DeviceId { get; private set; } = string.Empty;
    public string LicenseTokenHash { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsUsableAt(DateTimeOffset now) =>
        RevokedAt is null && now >= IssuedAt && now < ExpiresAt;

    public static OfflineMediaLicense Issue(
        Guid courseEntitlementId,
        Guid studentAccountId,
        string deviceId,
        string licenseTokenHash,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        if (courseEntitlementId == Guid.Empty) throw new ArgumentException("Entitlement is required.", nameof(courseEntitlementId));
        if (studentAccountId == Guid.Empty) throw new ArgumentException("Student account is required.", nameof(studentAccountId));
        if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 128)
            throw new ArgumentException("A bounded device identifier is required.", nameof(deviceId));
        if (string.IsNullOrWhiteSpace(licenseTokenHash) || licenseTokenHash.Length != 64 ||
            !licenseTokenHash.All(Uri.IsHexDigit))
            throw new ArgumentException("A SHA-256 hex digest is required; raw license secrets must not be stored.", nameof(licenseTokenHash));
        if (expiresAt <= issuedAt || expiresAt > issuedAt.AddDays(MaximumValidityDays))
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "Offline licenses may not exceed 180 days.");

        return new OfflineMediaLicense(Guid.NewGuid(), courseEntitlementId, studentAccountId,
            deviceId, licenseTokenHash.ToLowerInvariant(), issuedAt, expiresAt);
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (revokedAt < IssuedAt) throw new ArgumentOutOfRangeException(nameof(revokedAt));
        RevokedAt ??= revokedAt;
    }
}
