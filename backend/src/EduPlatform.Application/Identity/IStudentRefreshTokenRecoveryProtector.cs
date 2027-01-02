namespace EduPlatform.Application.Identity;

public interface IStudentRefreshTokenRecoveryProtector
{
    ProtectedStudentRefreshToken Protect(string tokenHash, Guid sessionId, Guid tokenFamilyId,
        Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt, string rawRefreshToken);
    string Unprotect(string keyId, string tokenHash, Guid sessionId, Guid tokenFamilyId,
        Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt,
        byte[] ciphertext, byte[] nonce, byte[] tag);
}
public sealed record ProtectedStudentRefreshToken(string KeyId, byte[] Ciphertext, byte[] Nonce, byte[] Tag);