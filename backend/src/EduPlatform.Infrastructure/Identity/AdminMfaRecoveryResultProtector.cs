using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using Microsoft.Extensions.Configuration;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>AES-256-GCM protector for short-lived MFA recovery results, using a key independent from TOTP.</summary>
public sealed class AdminMfaRecoveryResultProtector(IConfiguration configuration) : IAdminMfaRecoveryResultProtector
{
    public string KeyId => configuration["AdminSecurity:MfaRecoveryResultEncryptionKeyId"]
        ?? throw new InvalidOperationException("AdminSecurity:MfaRecoveryResultEncryptionKeyId must be configured.");

    public (byte[] Ciphertext, byte[] Nonce, byte[] Tag) Encrypt(
        Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt, ReadOnlySpan<byte> plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(GetKey(), tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, CreateAssociatedData(resultId, adminAccountId, expiresAt));
        return (ciphertext, nonce, tag);
    }

    public byte[] Decrypt(
        Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt,
        ReadOnlySpan<byte> ciphertext, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> tag)
    {
        if (nonce.Length != 12 || tag.Length != 16) throw new CryptographicException("Invalid MFA recovery result payload.");
        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(GetKey(), tag.Length);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, CreateAssociatedData(resultId, adminAccountId, expiresAt));
        return plaintext;
    }

    private byte[] GetKey()
    {
        var configured = configuration["AdminSecurity:MfaRecoveryResultEncryptionKey"];
        if (string.IsNullOrWhiteSpace(configured))
            throw new InvalidOperationException("AdminSecurity:MfaRecoveryResultEncryptionKey must be configured.");
        byte[] key;
        try { key = Convert.FromBase64String(configured); }
        catch (FormatException exception)
        {
            throw new InvalidOperationException("AdminSecurity:MfaRecoveryResultEncryptionKey must be a base64-encoded 32-byte key.", exception);
        }
        if (key.Length != 32)
            throw new InvalidOperationException("AdminSecurity:MfaRecoveryResultEncryptionKey must decode to exactly 32 bytes.");
        return key;
    }

    private static byte[] CreateAssociatedData(Guid resultId, Guid adminAccountId, DateTimeOffset expiresAt) =>
        Encoding.UTF8.GetBytes($"{resultId:D}|{adminAccountId:D}|{expiresAt.ToUnixTimeMilliseconds()}");
}
