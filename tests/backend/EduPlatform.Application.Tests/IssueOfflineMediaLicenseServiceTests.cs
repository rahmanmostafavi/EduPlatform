using System.Security.Cryptography;
using System.Text;
using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class IssueOfflineMediaLicenseServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task IssueOrRenew_RequiresValidKeyProofAndCreatesOpaqueToken()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var repository = new FakeRepository { Accept = true };
        var service = new IssueOfflineMediaLicenseService(repository, new FixedTimeProvider(Now));
        var entitlementId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var proof = CreateProof(key, studentId, entitlementId);

        var grant = await service.IssueOrRenewAsync(studentId, entitlementId,
            proof.PublicKey, proof.Nonce, proof.Timestamp, proof.Signature, CancellationToken.None);

        Assert.NotNull(grant);
        Assert.Equal(Now, grant.IssuedAt);
        Assert.Equal(Now.AddDays(180), grant.ExpiresAt);
        Assert.Equal(2, repository.MaximumActiveDevices);
        Assert.Equal(studentId, repository.License!.StudentAccountId);
        Assert.Equal(entitlementId, repository.License.CourseEntitlementId);
        Assert.Equal(64, repository.License.DeviceId.Length);
        Assert.Equal(proof.PublicKey, repository.License.DevicePublicKey);
        Assert.NotEqual(repository.License.LicenseTokenHash, grant.LicenseToken);
    }

    [Fact]
    public async Task IssueOrRenew_RejectsInvalidSignature()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var repository = new FakeRepository { Accept = true };
        var service = new IssueOfflineMediaLicenseService(repository, new FixedTimeProvider(Now));
        var studentId = Guid.NewGuid();
        var entitlementId = Guid.NewGuid();
        var proof = CreateProof(key, studentId, entitlementId);

        await Assert.ThrowsAsync<ArgumentException>(() => service.IssueOrRenewAsync(studentId,
            entitlementId, proof.PublicKey, proof.Nonce, proof.Timestamp,
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)), CancellationToken.None));
        Assert.Null(repository.License);
    }

    [Fact]
    public async Task IssueOrRenew_RejectsExpiredProof()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var repository = new FakeRepository { Accept = true };
        var service = new IssueOfflineMediaLicenseService(repository, new FixedTimeProvider(Now));
        var studentId = Guid.NewGuid();
        var entitlementId = Guid.NewGuid();
        var proof = CreateProof(key, studentId, entitlementId, Now.AddMinutes(-6));

        await Assert.ThrowsAsync<ArgumentException>(() => service.IssueOrRenewAsync(studentId,
            entitlementId, proof.PublicKey, proof.Nonce, proof.Timestamp, proof.Signature, CancellationToken.None));
        Assert.Null(repository.License);
    }

    [Fact]
    public async Task IssueOrRenew_ReturnsNullWhenRepositoryRejectsOwnershipOrDeviceLimit()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var repository = new FakeRepository { Accept = false };
        var service = new IssueOfflineMediaLicenseService(repository, new FixedTimeProvider(Now));
        var studentId = Guid.NewGuid();
        var entitlementId = Guid.NewGuid();
        var proof = CreateProof(key, studentId, entitlementId);

        var grant = await service.IssueOrRenewAsync(studentId, entitlementId,
            proof.PublicKey, proof.Nonce, proof.Timestamp, proof.Signature, CancellationToken.None);
        Assert.Null(grant);
    }

    private static (string PublicKey, string Nonce, long Timestamp, string Signature) CreateProof(
        ECDsa key, Guid studentId, Guid entitlementId, DateTimeOffset? timestamp = null)
    {
        var publicKey = key.ExportSubjectPublicKeyInfo();
        var publicKeyBase64 = Convert.ToBase64String(publicKey);
        var deviceId = Convert.ToHexString(SHA256.HashData(publicKey));
        var nonce = RandomNumberGenerator.GetBytes(32);
        var nonceBase64 = Convert.ToBase64String(nonce);
        var unixMs = (timestamp ?? Now).ToUnixTimeMilliseconds();
        var canonical = string.Join("\n", "EduPlatform.OfflineLicense.v1",
            studentId.ToString("D"), entitlementId.ToString("D"), deviceId,
            nonceBase64, unixMs.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var signature = key.SignData(Encoding.UTF8.GetBytes(canonical), HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence);
        return (publicKeyBase64, nonceBase64, unixMs, Convert.ToBase64String(signature));
    }

    private sealed class FakeRepository : IOfflineMediaLicenseRepository
    {
        public bool Accept { get; init; }
        public OfflineMediaLicense? License { get; private set; }
        public int MaximumActiveDevices { get; private set; }

        public Task<bool> IssueOrRenewAsync(OfflineMediaLicense license, int maximumActiveDevices,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            License = license;
            MaximumActiveDevices = maximumActiveDevices;
            return Task.FromResult(Accept);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
