namespace EduPlatform.Domain.Commerce;

/// <summary>Device-bound offline playback grant; secrets are represented only by digests.</summary>
public sealed class OfflineMediaLicense
{
    public const int MaximumValidityDays = 180;
    private OfflineMediaLicense() { }

    private OfflineMediaLicense(Guid id, Guid courseEntitlementId, Guid studentAccountId,
        string deviceId, string devicePublicKey, string proofNonceHash, string licenseTokenHash,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt)
    {
        Id = id;
        CourseEntitlementId = courseEntitlementId;
        StudentAccountId = studentAccountId;
        DeviceId = deviceId;
        DevicePublicKey = devicePublicKey;
        ProofNonceHash = proofNonceHash;
        LicenseTokenHash = licenseTokenHash;
        IssuedAt = issuedAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }
    public Guid CourseEntitlementId { get; private set; }
    public Guid StudentAccountId { get; private set; }
    /// <summary>SHA-256 fingerprint of the Android Keystore P-256 public key.</summary>
    public string DeviceId { get; private set; } = string.Empty;
    /// <summary>Base64 SubjectPublicKeyInfo; contains public material only.</summary>
    public string DevicePublicKey { get; private set; } = string.Empty;
    public string ProofNonceHash { get; private set; } = string.Empty;
    public string LicenseTokenHash { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsUsableAt(DateTimeOffset now) =>
        RevokedAt is null && now >= IssuedAt && now < ExpiresAt;

    public static OfflineMediaLicense Issue(Guid courseEntitlementId, Guid studentAccountId,
        string deviceId, string devicePublicKey, string proofNonceHash, string licenseTokenHash,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt)
    {
        if (courseEntitlementId == Guid.Empty) throw new ArgumentException("Entitlement is required.", nameof(courseEntitlementId));
        if (studentAccountId == Guid.Empty) throw new ArgumentException("Student account is required.", nameof(studentAccountId));
        if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length != 64 || !deviceId.All(Uri.IsHexDigit))
            throw new ArgumentException("Device identifier must be a SHA-256 public-key fingerprint.", nameof(deviceId));
        if (string.IsNullOrWhiteSpace(devicePublicKey) || devicePublicKey.Length > 1024)
            throw new ArgumentException("A bounded public key is required.", nameof(devicePublicKey));
        if (!IsSha256(proofNonceHash)) throw new ArgumentException("A SHA-256 proof nonce digest is required.", nameof(proofNonceHash));
        if (!IsSha256(licenseTokenHash)) throw new ArgumentException("A SHA-256 license-token digest is required.", nameof(licenseTokenHash));
        if (expiresAt <= issuedAt || expiresAt > issuedAt.AddDays(MaximumValidityDays))
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "Offline licenses may not exceed 180 days.");

        return new OfflineMediaLicense(Guid.NewGuid(), courseEntitlementId, studentAccountId,
            deviceId.ToLowerInvariant(), devicePublicKey, proofNonceHash.ToLowerInvariant(),
            licenseTokenHash.ToLowerInvariant(), issuedAt, expiresAt);
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (revokedAt < IssuedAt) throw new ArgumentOutOfRangeException(nameof(revokedAt));
        RevokedAt ??= revokedAt;
    }

    private static bool IsSha256(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length == 64 && value.All(Uri.IsHexDigit);
}
