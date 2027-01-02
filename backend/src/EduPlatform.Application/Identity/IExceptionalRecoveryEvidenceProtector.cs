using EduPlatform.Domain.Identity;

namespace EduPlatform.Application.Identity;

/// <summary>Protects minimal, authoritative recovery evidence snapshots with purpose-bound authenticated encryption.</summary>
public interface IExceptionalRecoveryEvidenceProtector
{
    ProtectedExceptionalRecoveryEvidence Protect(
        Guid caseId,
        RecoveryEvidenceCategory category,
        string sourceType,
        string sourceRecordId,
        DateTimeOffset capturedAt,
        ReadOnlySpan<byte> plaintextSnapshot);

    byte[] Unprotect(
        string keyId,
        Guid caseId,
        RecoveryEvidenceCategory category,
        string sourceType,
        string sourceRecordId,
        DateTimeOffset capturedAt,
        ReadOnlySpan<byte> ciphertext,
        ReadOnlySpan<byte> nonce,
        ReadOnlySpan<byte> authenticationTag);
}

public sealed record ProtectedExceptionalRecoveryEvidence(
    string KeyId,
    byte[] Ciphertext,
    byte[] Nonce,
    byte[] AuthenticationTag);
