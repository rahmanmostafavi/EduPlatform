using System.Security.Cryptography;
using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentRefreshTokenRecoveryProtectorTests
{
    private static IConfiguration Configuration(string activeKeyId, params (string Id, string Value)[] keys)
    {
        var values = new Dictionary<string, string?>
        {
            ["StudentSecurity:RefreshRecovery:ActiveKeyId"] = activeKeyId
        };
        foreach (var key in keys)
            values[$"StudentSecurity:RefreshRecovery:Keys:{key.Id}"] = key.Value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void ProtectAndUnprotectRoundTripBindsEveryIdentityField()
    {
        const string keyId = "student-v1";
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var protector = new StudentRefreshTokenRecoveryProtector(Configuration(keyId, (keyId, key)));
        var tokenHash = Convert.ToHexString(SHA256.HashData("consumed-token"u8));
        var sessionId = Guid.NewGuid();
        var familyId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(2);

        var encrypted = protector.Protect(tokenHash, sessionId, familyId, accountId, requestId, expiresAt, "replacement-token");
        var recovered = protector.Unprotect(encrypted.KeyId, tokenHash, sessionId, familyId,
            accountId, requestId, expiresAt, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag);

        Assert.Equal("replacement-token", recovered);
        Assert.Equal(12, encrypted.Nonce.Length);
        Assert.Equal(16, encrypted.Tag.Length);
        Assert.NotEqual("replacement-token", System.Text.Encoding.UTF8.GetString(encrypted.Ciphertext));
    }

    [Fact]
    public void UnprotectRejectsTamperingWithCiphertextOrAssociatedIdentity()
    {
        const string keyId = "student-v1";
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var protector = new StudentRefreshTokenRecoveryProtector(Configuration(keyId, (keyId, key)));
        var hash = Convert.ToHexString(SHA256.HashData("consumed-token"u8));
        var sessionId = Guid.NewGuid();
        var familyId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var expiry = DateTimeOffset.UtcNow.AddMinutes(2);
        var encrypted = protector.Protect(hash, sessionId, familyId, accountId, requestId, expiry, "replacement-token");

        var tampered = encrypted.Ciphertext.ToArray();
        tampered[0] ^= 0x20;
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, hash, sessionId, familyId,
            accountId, requestId, expiry, tampered, encrypted.Nonce, encrypted.Tag));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, hash, sessionId, familyId,
            accountId, Guid.NewGuid(), expiry, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, hash, sessionId, familyId,
            Guid.NewGuid(), requestId, expiry, encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, hash, sessionId, familyId,
            accountId, requestId, expiry.AddSeconds(1), encrypted.Ciphertext, encrypted.Nonce, encrypted.Tag));
    }

    [Fact]
    public void MissingOrRetiredKeyFailsClosed()
    {
        var missing = new StudentRefreshTokenRecoveryProtector(Configuration("missing"));
        Assert.ThrowsAny<CryptographicException>(() => missing.Unprotect("missing", new string('A', 64),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(1),
            [1, 2], new byte[12], new byte[16]));
    }
}
