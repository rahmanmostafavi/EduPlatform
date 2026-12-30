using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EduPlatform.Application.Identity;
using Microsoft.Extensions.Configuration;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>Purpose-bound AES-256-GCM protection for short-lived student refresh retry responses.</summary>
public sealed class StudentRefreshTokenRecoveryProtector(IConfiguration configuration)
    : IStudentRefreshTokenRecoveryProtector
{
    private const string KeyRingPath = "StudentSecurity:RefreshRecovery:Keys";
    private const string ActiveKeyIdPath = "StudentSecurity:RefreshRecovery:ActiveKeyId";

    public ProtectedStudentRefreshToken Protect(string tokenHash, Guid sessionId, Guid tokenFamilyId,
        Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt, string rawRefreshToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawRefreshToken);
        var keyId = configuration[ActiveKeyIdPath];
        if (!IsValidKeyId(keyId)) throw new InvalidOperationException($"{ActiveKeyIdPath} must contain a valid key identifier.");
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plaintext = Encoding.UTF8.GetBytes(rawRefreshToken);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(GetKey(keyId!), tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(tokenHash, sessionId, tokenFamilyId, studentAccountId, requestId, expiresAt));
        CryptographicOperations.ZeroMemory(plaintext);
        return new ProtectedStudentRefreshToken(keyId!, ciphertext, nonce, tag);
    }

    public string Unprotect(string keyId, string tokenHash, Guid sessionId, Guid tokenFamilyId,
        Guid studentAccountId, Guid requestId, DateTimeOffset expiresAt, byte[] ciphertext, byte[] nonce, byte[] tag)
    {
        if (nonce.Length != 12 || tag.Length != 16 || ciphertext.Length == 0)
            throw new CryptographicException("Invalid refresh recovery payload.");
        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(GetKey(keyId), tag.Length);
        aes.Decrypt(nonce, ciphertext, tag, plaintext,
            AssociatedData(tokenHash, sessionId, tokenFamilyId, studentAccountId, requestId, expiresAt));
        try { return Encoding.UTF8.GetString(plaintext); }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    private byte[] GetKey(string keyId)
    {
        if (!IsValidKeyId(keyId)) throw new CryptographicException("Invalid refresh recovery key ID.");
        var encoded = configuration[$"{KeyRingPath}:{keyId}"];
        if (string.IsNullOrWhiteSpace(encoded)) throw new CryptographicException("Refresh recovery key is unavailable.");
        byte[] key;
        try { key = Convert.FromBase64String(encoded); }
        catch (FormatException exception) { throw new InvalidOperationException("Refresh recovery key must be base64 encoded.", exception); }
        if (key.Length != 32) throw new InvalidOperationException("Refresh recovery key must decode to exactly 32 bytes.");
        return key;
    }

    private static bool IsValidKeyId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 100 &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9._-]{1,100}\z", RegexOptions.CultureInvariant);

    private static byte[] AssociatedData(string tokenHash, Guid sessionId, Guid familyId,
        Guid accountId, Guid requestId, DateTimeOffset expiresAt) =>
        Encoding.UTF8.GetBytes($"student-refresh-v1|{tokenHash}|{sessionId:D}|{familyId:D}|{accountId:D}|{requestId:D}|{expiresAt.ToUnixTimeMilliseconds()}");
}