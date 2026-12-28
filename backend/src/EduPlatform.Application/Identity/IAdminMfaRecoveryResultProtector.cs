namespace EduPlatform.Application.Identity;

public interface IAdminMfaRecoveryResultProtector
{
    string KeyId { get; }
    (byte[] Ciphertext, byte[] Nonce, byte[] Tag) Encrypt(
        Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt, ReadOnlySpan<byte> plaintext);
    byte[] Decrypt(
        string keyId, Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt,
        ReadOnlySpan<byte> ciphertext, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> tag);
}
