using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.Extensions.Configuration;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>
/// AES-256-GCM protection for minimal recovery evidence snapshots.
/// Associated data binds ciphertext to its case and authoritative source metadata.
/// </summary>
public sealed class ExceptionalRecoveryEvidenceProtector(IConfiguration configuration)
    : IExceptionalRecoveryEvidenceProtector
{
    private const string KeyRingPath = "StudentSecurity:ExceptionalRecoveryEvidence:Keys";
    private const string ActiveKeyIdPath = "StudentSecurity:ExceptionalRecoveryEvidence:ActiveKeyId";
    private const int MaximumSnapshotBytes = 1_048_576;

    public ProtectedExceptionalRecoveryEvidence Protect(
        Guid caseId,
        RecoveryEvidenceCategory category,
        string sourceType,
        string sourceRecordId,
        DateTimeOffset capturedAt,
        ReadOnlySpan<byte> plaintextSnapshot)
    {
        ValidateMetadata(caseId, category, sourceType, sourceRecordId);
        if (plaintextSnapshot.IsEmpty || plaintextSnapshot.Length > MaximumSnapshotBytes)
            throw new ArgumentOutOfRangeException(nameof(plaintextSnapshot), "Evidence snapshot must contain 1 to 1,048,576 bytes.");

        var keyId = configuration[ActiveKeyIdPath];
        if (!IsValidKeyId(keyId))
            throw new InvalidOperationException($"{ActiveKeyIdPath} must contain a valid key identifier.");

        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintextSnapshot.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(GetKey(keyId!), tag.Length);
        aes.Encrypt(nonce, plaintextSnapshot, ciphertext, tag,
            AssociatedData(caseId, category, sourceType, sourceRecordId, capturedAt));

        return new ProtectedExceptionalRecoveryEvidence(keyId!, ciphertext, nonce, tag);
    }

    public byte[] Unprotect(
        string keyId,
        Guid caseId,
        RecoveryEvidenceCategory category,
        string sourceType,
        string sourceRecordId,
        DateTimeOffset capturedAt,
        ReadOnlySpan<byte> ciphertext,
        ReadOnlySpan<byte> nonce,
        ReadOnlySpan<byte> authenticationTag)
    {
        ValidateMetadata(caseId, category, sourceType, sourceRecordId);
        if (!IsValidKeyId(keyId) || ciphertext.IsEmpty || ciphertext.Length > MaximumSnapshotBytes ||
            nonce.Length != 12 || authenticationTag.Length != 16)
            throw new CryptographicException("Invalid exceptional recovery evidence envelope.");

        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(GetKey(keyId), authenticationTag.Length);
        aes.Decrypt(nonce, ciphertext, authenticationTag, plaintext,
            AssociatedData(caseId, category, sourceType, sourceRecordId, capturedAt));
        return plaintext;
    }

    private byte[] GetKey(string keyId)
    {
        if (!IsValidKeyId(keyId))
            throw new CryptographicException("Invalid exceptional recovery evidence key ID.");

        var encoded = configuration[$"{KeyRingPath}:{keyId}"];
        if (string.IsNullOrWhiteSpace(encoded))
            throw new CryptographicException("Exceptional recovery evidence encryption key is unavailable.");

        byte[] key;
        try
        {
            key = Convert.FromBase64String(encoded);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException("Exceptional recovery evidence key must be base64 encoded.", exception);
        }

        if (key.Length != 32)
            throw new InvalidOperationException("Exceptional recovery evidence key must decode to exactly 32 bytes.");

        return key;
    }

    private static void ValidateMetadata(Guid caseId, RecoveryEvidenceCategory category, string sourceType, string sourceRecordId)
    {
        if (caseId == Guid.Empty || !Enum.IsDefined(category))
            throw new ArgumentException("A valid recovery case and evidence category are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRecordId);
        if (sourceType.Length > 40 || sourceRecordId.Length > 128)
            throw new ArgumentOutOfRangeException(nameof(sourceRecordId), "Evidence source metadata exceeds its storage bounds.");
    }

    private static bool IsValidKeyId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 100 &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9._-]{1,100}\z", RegexOptions.CultureInvariant);

    private static byte[] AssociatedData(
        Guid caseId,
        RecoveryEvidenceCategory category,
        string sourceType,
        string sourceRecordId,
        DateTimeOffset capturedAt) =>
        Encoding.UTF8.GetBytes(
            $"exceptional-recovery-evidence-v1|{caseId:D}|{(int)category}|{sourceType}|{sourceRecordId}|{capturedAt.ToUnixTimeMilliseconds()}");
}
