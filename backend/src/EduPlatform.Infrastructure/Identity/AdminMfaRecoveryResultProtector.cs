using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EduPlatform.Application.Identity;
using Microsoft.Extensions.Configuration;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>AES-256-GCM protector supporting an active encryption key and retained decryption keys.</summary>
public sealed class AdminMfaRecoveryResultProtector(IConfiguration configuration) : IAdminMfaRecoveryResultProtector
{
    private const string KeyRingPath = "AdminSecurity:MfaRecoveryResultEncryption:Keys";
    private const string ActiveKeyIdPath = "AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId";

    public string KeyId
    {
        get
        {
            var id = configuration[ActiveKeyIdPath];
            if (!IsValidKeyId(id))
                throw new InvalidOperationException($"{ActiveKeyIdPath} must be configured with a key ID containing only letters, digits, dot, underscore, or hyphen (max 100 characters).");
            _ = GetKey(id!);
            return id!;
        }
    }

    public (byte[] Ciphertext, byte[] Nonce, byte[] Tag) Encrypt(
        Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt, ReadOnlySpan<byte> plaintext)
    {
        var keyId = KeyId;
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(GetKey(keyId), tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, CreateAssociatedData(resultId, adminAccountId, expiresAt));
        return (ciphertext, nonce, tag);
    }

    public byte[] Decrypt(
        string keyId, Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt,
        ReadOnlySpan<byte> ciphertext, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> tag)
    {
        if (nonce.Length != 12 || tag.Length != 16)
            throw new CryptographicException("Invalid MFA recovery result payload.");
        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(GetKey(keyId), tag.Length);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, CreateAssociatedData(resultId, adminAccountId, expiresAt));
        return plaintext;
    }

    private byte[] GetKey(string keyId)
    {
        if (!IsValidKeyId(keyId))
            throw new CryptographicException("Invalid MFA recovery result key ID.");
        var configured = configuration[$"{KeyRingPath}:{keyId}"];
        if (string.IsNullOrWhiteSpace(configured))
            throw new CryptographicException("MFA recovery result encryption key is unavailable.");
        byte[] key;
        try { key = Convert.FromBase64String(configured); }
        catch (FormatException exception)
        {
            throw new InvalidOperationException($"Configured MFA recovery key '{keyId}' must be base64-encoded.", exception);
        }
        if (key.Length != 32)
            throw new InvalidOperationException($"Configured MFA recovery key '{keyId}' must decode to exactly 32 bytes.");
        return key;
    }

    private static bool IsValidKeyId(string? keyId) =>
        !string.IsNullOrEmpty(keyId) && keyId.Length <= 100 && Regex.IsMatch(keyId, @"\A[A-Za-z0-9._-]{1,100}\z", RegexOptions.CultureInvariant);

    private static byte[] CreateAssociatedData(Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt) =>
        Encoding.UTF8.GetBytes($"{resultId:D}|{adminAccountId:D}|{expiresAt.ToUnixTimeMilliseconds()}");
}
