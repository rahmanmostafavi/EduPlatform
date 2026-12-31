using System.Security.Cryptography;

namespace EduPlatform.Domain.Identity;

/// <summary>A purpose-bound, phone-bound OTP challenge. The raw OTP is never stored.</summary>
public sealed class OtpChallenge
{
    public const int MaximumAttempts = 5;
    public const int MaximumPurposeLength = 64;

    private OtpChallenge() { }

    private OtpChallenge(
        Guid id,
        string phoneNumberE164,
        string purpose,
        byte[] codeHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        DateTimeOffset nextRequestAllowedAt)
    {
        Id = id;
        PhoneNumberE164 = phoneNumberE164;
        Purpose = purpose;
        CodeHash = codeHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        NextRequestAllowedAt = nextRequestAllowedAt;
        Status = OtpChallengeStatus.PendingDelivery;
    }

    public Guid Id { get; private set; }
    public string PhoneNumberE164 { get; private set; } = string.Empty;
    public string Purpose { get; private set; } = string.Empty;
    public byte[] CodeHash { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset NextRequestAllowedAt { get; private set; }
    public int Attempts { get; private set; }
    public OtpChallengeStatus Status { get; private set; }

    public static OtpChallenge CreatePendingDelivery(
        string phoneNumberE164,
        string purpose,
        byte[] codeHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        DateTimeOffset nextRequestAllowedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentNullException.ThrowIfNull(codeHash);
        if (phoneNumberE164.Length > 13)
            throw new ArgumentOutOfRangeException(nameof(phoneNumberE164));
        if (purpose.Length > MaximumPurposeLength ||
            purpose.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '_'))
            throw new ArgumentException("OTP purpose must be a short ASCII identifier.", nameof(purpose));
        if (codeHash.Length != 32)
            throw new ArgumentException("OTP HMAC digest must be exactly 32 bytes.", nameof(codeHash));
        if (expiresAt <= createdAt || nextRequestAllowedAt < createdAt)
            throw new ArgumentException("OTP challenge timestamps are inconsistent.");

        return new OtpChallenge(Guid.NewGuid(), phoneNumberE164, purpose, codeHash.ToArray(),
            createdAt, expiresAt, nextRequestAllowedAt);
    }

    private void EraseCodeHash()
    {
        CryptographicOperations.ZeroMemory(CodeHash);
        // Replace the array reference so EF Core detects the mutation and persists the erased digest.
        CodeHash = new byte[32];
    }

    public void ActivateAfterSuccessfulDelivery(DateTimeOffset now)
    {
        if (Status != OtpChallengeStatus.PendingDelivery || now >= ExpiresAt)
            throw new InvalidOperationException("Only a pending, unexpired OTP challenge can be activated.");
        Status = OtpChallengeStatus.Active;
    }

    public void MarkDeliveryFailed()
    {
        if (Status != OtpChallengeStatus.PendingDelivery)
            throw new InvalidOperationException("Only a pending OTP challenge can fail delivery.");
        Status = OtpChallengeStatus.Failed;
        EraseCodeHash();
    }

    public bool Matches(byte[] candidateHash)
    {
        ArgumentNullException.ThrowIfNull(candidateHash);
        return candidateHash.Length == CodeHash.Length &&
            CryptographicOperations.FixedTimeEquals(CodeHash, candidateHash);
    }

    public void RegisterFailedAttempt()
    {
        if (Status != OtpChallengeStatus.Active)
            throw new InvalidOperationException("Only active OTP challenges accept verification attempts.");
        Attempts++;
        if (Attempts >= MaximumAttempts)
        {
            Status = OtpChallengeStatus.Locked;
            CryptographicOperations.ZeroMemory(CodeHash);
        }
    }

    public void Invalidate()
    {
        if (Status is not OtpChallengeStatus.PendingDelivery and not OtpChallengeStatus.Active)
            return;
        Status = OtpChallengeStatus.Failed;
        CryptographicOperations.ZeroMemory(CodeHash);
    }

    public void Expire(DateTimeOffset now)
    {
        if (Status != OtpChallengeStatus.Active || now < ExpiresAt)
            throw new InvalidOperationException("Only an expired active OTP challenge can be expired.");
        Status = OtpChallengeStatus.Failed;
        CryptographicOperations.ZeroMemory(CodeHash);
    }

    public void Consume(DateTimeOffset now)
    {
        if (Status != OtpChallengeStatus.Active || now >= ExpiresAt)
            throw new InvalidOperationException("Only an active, unexpired OTP challenge can be consumed.");
        Status = OtpChallengeStatus.Consumed;
        CryptographicOperations.ZeroMemory(CodeHash);
    }
}
