using System.Security.Cryptography;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class ExceptionalRecoveryEvidenceProtectorTests
{
    private static IConfiguration Configuration(string activeKeyId, params (string Id, string Value)[] keys)
    {
        var values = new Dictionary<string, string?>
        {
            ["StudentSecurity:ExceptionalRecoveryEvidence:ActiveKeyId"] = activeKeyId
        };
        foreach (var key in keys)
            values[$"StudentSecurity:ExceptionalRecoveryEvidence:Keys:{key.Id}"] = key.Value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void ProtectAndUnprotectRoundTripBindsCaseAndSourceMetadata()
    {
        const string keyId = "recovery-v1";
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var protector = new ExceptionalRecoveryEvidenceProtector(Configuration(keyId, (keyId, key)));
        var caseId = Guid.NewGuid();
        var capturedAt = DateTimeOffset.Parse("2027-01-01T12:00:00Z");
        byte[] snapshot = "verified purchase reference and amount"u8.ToArray();

        var encrypted = protector.Protect(caseId, RecoveryEvidenceCategory.PaymentLedger,
            "payment-ledger", "payment-123", capturedAt, snapshot);
        var decrypted = protector.Unprotect(encrypted.KeyId, caseId, RecoveryEvidenceCategory.PaymentLedger,
            "payment-ledger", "payment-123", capturedAt, encrypted.Ciphertext, encrypted.Nonce, encrypted.AuthenticationTag);

        Assert.Equal(snapshot, decrypted);
        Assert.Equal(keyId, encrypted.KeyId);
        Assert.Equal(12, encrypted.Nonce.Length);
        Assert.Equal(16, encrypted.AuthenticationTag.Length);
        Assert.NotEqual(snapshot, encrypted.Ciphertext);
    }

    [Fact]
    public void UnprotectRejectsChangedCaseCategorySourceOrCaptureTime()
    {
        const string keyId = "recovery-v1";
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var protector = new ExceptionalRecoveryEvidenceProtector(Configuration(keyId, (keyId, key)));
        var caseId = Guid.NewGuid();
        var capturedAt = DateTimeOffset.UtcNow;
        var encrypted = protector.Protect(caseId, RecoveryEvidenceCategory.PurchaseRecord,
            "purchase", "purchase-1", capturedAt, [1, 2, 3, 4]);

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, Guid.NewGuid(),
            RecoveryEvidenceCategory.PurchaseRecord, "purchase", "purchase-1", capturedAt,
            encrypted.Ciphertext, encrypted.Nonce, encrypted.AuthenticationTag));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, caseId,
            RecoveryEvidenceCategory.PaymentLedger, "purchase", "purchase-1", capturedAt,
            encrypted.Ciphertext, encrypted.Nonce, encrypted.AuthenticationTag));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, caseId,
            RecoveryEvidenceCategory.PurchaseRecord, "purchase", "purchase-2", capturedAt,
            encrypted.Ciphertext, encrypted.Nonce, encrypted.AuthenticationTag));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(keyId, caseId,
            RecoveryEvidenceCategory.PurchaseRecord, "purchase", "purchase-1", capturedAt.AddSeconds(1),
            encrypted.Ciphertext, encrypted.Nonce, encrypted.AuthenticationTag));
    }

    [Fact]
    public void RetiredKeyCanDecryptExistingEvidenceAfterRotation()
    {
        const string oldId = "recovery-v1";
        const string newId = "recovery-v2";
        var oldKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var newKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var oldProtector = new ExceptionalRecoveryEvidenceProtector(Configuration(oldId, (oldId, oldKey)));
        var rotatedProtector = new ExceptionalRecoveryEvidenceProtector(
            Configuration(newId, (oldId, oldKey), (newId, newKey)));
        var caseId = Guid.NewGuid();
        var capturedAt = DateTimeOffset.UtcNow;
        byte[] snapshot = [9, 8, 7, 6];

        var encrypted = oldProtector.Protect(caseId, RecoveryEvidenceCategory.SecurityEvent,
            "security-event", "event-1", capturedAt, snapshot);
        var decrypted = rotatedProtector.Unprotect(encrypted.KeyId, caseId,
            RecoveryEvidenceCategory.SecurityEvent, "security-event", "event-1", capturedAt,
            encrypted.Ciphertext, encrypted.Nonce, encrypted.AuthenticationTag);

        Assert.Equal(snapshot, decrypted);
    }

    [Fact]
    public void KeyIdentifiersRespectThePersistedEightyCharacterLimit()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var acceptedId = new string('a', 80);
        var accepted = new ExceptionalRecoveryEvidenceProtector(
            Configuration(acceptedId, (acceptedId, key)));
        var encrypted = accepted.Protect(Guid.NewGuid(), RecoveryEvidenceCategory.PaymentLedger,
            "payment", "payment-1", DateTimeOffset.UtcNow, [1, 2, 3]);
        Assert.Equal(acceptedId, encrypted.KeyId);

        var rejectedId = new string('b', 81);
        var rejected = new ExceptionalRecoveryEvidenceProtector(
            Configuration(rejectedId, (rejectedId, key)));
        Assert.Throws<InvalidOperationException>(() => rejected.Protect(Guid.NewGuid(),
            RecoveryEvidenceCategory.PaymentLedger, "payment", "payment-1", DateTimeOffset.UtcNow, [1]));
    }

    [Fact]
    public void MissingKeyAndMalformedInputsFailClosed()
    {
        var missing = new ExceptionalRecoveryEvidenceProtector(Configuration("missing"));
        Assert.ThrowsAny<CryptographicException>(() => missing.Unprotect("missing", Guid.NewGuid(),
            RecoveryEvidenceCategory.PaymentLedger, "payment", "payment-1", DateTimeOffset.UtcNow,
            [1], new byte[12], new byte[16]));

        var keyId = "recovery-v1";
        var invalidKey = new ExceptionalRecoveryEvidenceProtector(
            Configuration(keyId, (keyId, Convert.ToBase64String(new byte[16]))));
        Assert.Throws<InvalidOperationException>(() => invalidKey.Protect(Guid.NewGuid(),
            RecoveryEvidenceCategory.PaymentLedger, "payment", "payment-1", DateTimeOffset.UtcNow, [1]));

        var validKey = new ExceptionalRecoveryEvidenceProtector(Configuration(
            keyId, (keyId, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))));
        Assert.Throws<ArgumentOutOfRangeException>(() => validKey.Protect(Guid.NewGuid(),
            RecoveryEvidenceCategory.PaymentLedger, "payment", "payment-1", DateTimeOffset.UtcNow, []));
        Assert.Throws<ArgumentException>(() => validKey.Protect(Guid.Empty,
            RecoveryEvidenceCategory.PaymentLedger, "payment", "payment-1", DateTimeOffset.UtcNow, [1]));
    }
}
