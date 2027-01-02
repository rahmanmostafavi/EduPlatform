using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Identity;
using Microsoft.Extensions.Configuration;

namespace EduPlatform.Infrastructure.Identity;

/// <summary>RFC 6238 TOTP with AES-256-GCM protection for secrets at rest.</summary>
public sealed class AdminTotpService(IConfiguration configuration) : IAdminTotpService
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int SecretSize = 20;
    private const int TimeStepSeconds = 30;
    private const int Digits = 6;

    public string GenerateSecret() => EncodeBase32(RandomNumberGenerator.GetBytes(SecretSize));

    public string ProtectSecret(string secret)
    {
        var key = GetEncryptionKey();
        var plaintext = Encoding.UTF8.GetBytes(secret);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, tag.Length))
            aes.Encrypt(nonce, plaintext, ciphertext, tag);
        return Convert.ToBase64String([.. nonce, .. tag, .. ciphertext]);
    }

    public string UnprotectSecret(string encryptedSecret)
    {
        var payload = Convert.FromBase64String(encryptedSecret);
        if (payload.Length < 29) throw new CryptographicException("Encrypted TOTP secret is invalid.");
        var nonce = payload[..12];
        var tag = payload[12..28];
        var ciphertext = payload[28..];
        var plaintext = new byte[ciphertext.Length];
        using (var aes = new AesGcm(GetEncryptionKey(), tag.Length))
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return Encoding.UTF8.GetString(plaintext);
    }

    public long? FindMatchingTimeStep(string secret, string code, DateTimeOffset now)
    {
        if (code.Length != Digits || code.Any(character => character is < '0' or > '9')) return null;
        byte[] key;
        try { key = DecodeBase32(secret); }
        catch (FormatException) { return null; }

        var currentStep = now.ToUnixTimeSeconds() / TimeStepSeconds;
        long? matchedStep = null;
        for (var offset = -1; offset <= 1; offset++)
        {
            var step = currentStep + offset;
            if (step < 0) continue;
            var counter = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(step));
            var hash = HMACSHA1.HashData(key, counter);
            var index = hash[^1] & 0x0f;
            var binary = ((hash[index] & 0x7f) << 24) |
                         ((hash[index + 1] & 0xff) << 16) |
                         ((hash[index + 2] & 0xff) << 8) |
                         (hash[index + 3] & 0xff);
            var expected = (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(code)))
                matchedStep = step;
        }
        return matchedStep;
    }

    public bool VerifyCode(string secret, string code, DateTimeOffset now) =>
        FindMatchingTimeStep(secret, code, now) is not null;

    public string CreateProvisioningUri(string issuer, string accountName, string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountName);
        var label = Uri.EscapeDataString($"{issuer}:{accountName}");
        return $"otpauth://totp/{label}?secret={secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits=6&period=30";
    }

    private byte[] GetEncryptionKey()
    {
        var configured = configuration["AdminSecurity:TotpEncryptionKey"];
        if (string.IsNullOrWhiteSpace(configured))
            throw new InvalidOperationException("AdminSecurity:TotpEncryptionKey must be configured for TOTP secret encryption.");
        byte[] key;
        try { key = Convert.FromBase64String(configured); }
        catch (FormatException exception)
        {
            throw new InvalidOperationException("AdminSecurity:TotpEncryptionKey must be a base64-encoded 32-byte key.", exception);
        }
        if (key.Length != 32)
            throw new InvalidOperationException("AdminSecurity:TotpEncryptionKey must decode to exactly 32 bytes.");
        return key;
    }

    private static string EncodeBase32(ReadOnlySpan<byte> data)
    {
        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                output.Append(Base32Alphabet[(buffer >> (bitsLeft - 5)) & 31]);
                bitsLeft -= 5;
            }
        }
        if (bitsLeft > 0) output.Append(Base32Alphabet[(buffer << (5 - bitsLeft)) & 31]);
        return output.ToString();
    }

    private static byte[] DecodeBase32(string value)
    {
        var output = new List<byte>();
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var character in value.TrimEnd('=').ToUpperInvariant())
        {
            var index = Base32Alphabet.IndexOf(character);
            if (index < 0) throw new FormatException("Invalid Base32 character.");
            buffer = (buffer << 5) | index;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                output.Add((byte)(buffer >> (bitsLeft - 8)));
                bitsLeft -= 8;
            }
        }
        return output.ToArray();
    }
}
