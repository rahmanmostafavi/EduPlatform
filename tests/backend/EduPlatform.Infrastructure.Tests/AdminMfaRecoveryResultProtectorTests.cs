using System.Security.Cryptography;
using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminMfaRecoveryResultProtectorTests
{
    private static IConfiguration CreateConfiguration(string? key = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = "test-key-v1"
        };
        if (key is not null) values["AdminSecurity:MfaRecoveryResultEncryption:Keys:test-key-v1"] = key;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void EncryptAndDecryptRoundTripBindsPayloadToResultAndAdministrator()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var protector = new AdminMfaRecoveryResultProtector(CreateConfiguration(key));
        var resultId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var expiresAt = DateTimeOffset.Parse("2026-12-28T12:05:00Z");
        var plaintext = System.Text.Encoding.UTF8.GetBytes("refresh-token|recovery-codes");

        var encrypted = protector.Encrypt(resultId, adminId, expiresAt, plaintext);
        var decrypted = protector.Decrypt(
            resultId, adminId, expiresAt, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag);

        Assert.Equal(plaintext, decrypted);
        Assert.Equal("test-key-v1", protector.KeyId);
    }

    [Fact]
    public void DecryptRejectsChangedAssociatedDataAndTamperedCiphertext()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var protector = new AdminMfaRecoveryResultProtector(CreateConfiguration(key));
        var resultId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var expiresAt = DateTimeOffset.Parse("2026-12-28T12:05:00Z");
        var encrypted = protector.Encrypt(resultId, adminId, expiresAt, [1, 2, 3, 4]);

        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(
            resultId, Guid.NewGuid(), expiresAt, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag));

        var tampered = encrypted.Ciphertext.ToArray();
        tampered[0] ^= 0x40;
        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(
            resultId, adminId, expiresAt, tampered, encrypted.Nonce, encrypted.Tag));
    }

    [Fact]
    public void MissingOrInvalidEncryptionKeyFailsClosed()
    {
        var missing = new AdminMfaRecoveryResultProtector(CreateConfiguration());
        Assert.Throws<InvalidOperationException>(() =>
            missing.Encrypt(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(5), [1]));

        var invalid = new AdminMfaRecoveryResultProtector(CreateConfiguration(Convert.ToBase64String(new byte[16])));
        Assert.Throws<InvalidOperationException>(() =>
            invalid.Encrypt(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(5), [1]));
    }
}
