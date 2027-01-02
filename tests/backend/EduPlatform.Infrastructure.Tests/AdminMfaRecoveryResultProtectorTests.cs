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
            protector.KeyId, resultId, adminId, expiresAt, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag);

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
            protector.KeyId, resultId, Guid.NewGuid(), expiresAt, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag));

        var tampered = encrypted.Ciphertext.ToArray();
        tampered[0] ^= 0x40;
        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(
            protector.KeyId, resultId, adminId, expiresAt, tampered, encrypted.Nonce, encrypted.Tag));

        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(
            protector.KeyId, resultId, adminId, expiresAt.AddMilliseconds(1),
            encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag));

        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(
            protector.KeyId, resultId, adminId, expiresAt,
            encrypted.Ciphertext, encrypted.Nonce[..^1], encrypted.Tag));

        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(
            protector.KeyId, resultId, adminId, expiresAt,
            encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag[..^1]));
    }

    [Fact]
    public void RetiredKeyCanDecryptExistingPayloadAfterActiveKeyRotation()
    {
        var oldKeyId = "key-v1";
        var newKeyId = "key-v2";
        var oldKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var newKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var oldConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = oldKeyId,
            [$"AdminSecurity:MfaRecoveryResultEncryption:Keys:{oldKeyId}"] = oldKey
        }).Build();
        var rotatedConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = newKeyId,
            [$"AdminSecurity:MfaRecoveryResultEncryption:Keys:{oldKeyId}"] = oldKey,
            [$"AdminSecurity:MfaRecoveryResultEncryption:Keys:{newKeyId}"] = newKey
        }).Build();
        var oldProtector = new AdminMfaRecoveryResultProtector(oldConfig);
        var rotatedProtector = new AdminMfaRecoveryResultProtector(rotatedConfig);
        var resultId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(4);
        byte[] plaintext = [8, 7, 6, 5];

        var oldEncrypted = oldProtector.Encrypt(resultId, adminId, expiresAt, plaintext);
        var decryptAfterRotation = rotatedProtector.Decrypt(oldKeyId, resultId, adminId, expiresAt,
            oldEncrypted.Ciphertext, oldEncrypted.Nonce, oldEncrypted.Tag);
        var newEncrypted = rotatedProtector.Encrypt(resultId, adminId, expiresAt, plaintext);
        var decryptNew = rotatedProtector.Decrypt(newKeyId, resultId, adminId, expiresAt,
            newEncrypted.Ciphertext, newEncrypted.Nonce, newEncrypted.Tag);

        Assert.Equal(plaintext, decryptAfterRotation);
        Assert.Equal(plaintext, decryptNew);
        Assert.Equal(newKeyId, rotatedProtector.KeyId);
    }

    [Fact]
    public void DecryptRejectsUnknownRetiredKeyId()
    {
        var protector = new AdminMfaRecoveryResultProtector(CreateConfiguration(
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt("removed-key", Guid.NewGuid(),
            Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(1), [1], new byte[12], new byte[16]));
    }

    [Fact]
    public void ActiveKeyIdRejectsNewlineAndConfigurationPathCharacters()
    {
        var values = new Dictionary<string, string?>
        {
            ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = "key-v1\n",
            ["AdminSecurity:MfaRecoveryResultEncryption:Keys:key-v1\n"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        };
        var protector = new AdminMfaRecoveryResultProtector(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        Assert.Throws<InvalidOperationException>(() => _ = protector.KeyId);
    }

    [Fact]
    public void MissingOrInvalidEncryptionKeyFailsClosed()
    {
        var missing = new AdminMfaRecoveryResultProtector(CreateConfiguration());
        Assert.ThrowsAny<CryptographicException>(() =>
            missing.Encrypt(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(5), [1]));

        var invalid = new AdminMfaRecoveryResultProtector(CreateConfiguration(Convert.ToBase64String(new byte[16])));
        Assert.Throws<InvalidOperationException>(() =>
            invalid.Encrypt(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(5), [1]));
    }
}
