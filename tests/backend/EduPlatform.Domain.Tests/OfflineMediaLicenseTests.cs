using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class OfflineMediaLicenseTests
{
    private static readonly Guid EntitlementId = Guid.NewGuid();
    private static readonly Guid StudentId = Guid.NewGuid();
    private const string DeviceId = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string PublicKey = "AQIDBA==";
    private const string NonceHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string TokenHash = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
    private static readonly DateTimeOffset IssuedAt = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private static OfflineMediaLicense Create(DateTimeOffset? expiry = null) =>
        OfflineMediaLicense.Issue(EntitlementId, StudentId, DeviceId, PublicKey, NonceHash,
            TokenHash, IssuedAt, expiry ?? IssuedAt.AddDays(180));

    [Fact]
    public void Issue_CreatesDeviceBoundLicenseWithMaximum180DayValidity()
    {
        var license = Create();
        Assert.Equal(DeviceId, license.DeviceId);
        Assert.Equal(PublicKey, license.DevicePublicKey);
        Assert.Equal(NonceHash, license.ProofNonceHash);
        Assert.True(license.IsUsableAt(IssuedAt));
        Assert.False(license.IsUsableAt(license.ExpiresAt));
    }

    [Fact]
    public void Issue_RejectsValidityLongerThan180Days() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(IssuedAt.AddDays(180).AddTicks(1)));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("device")]
    public void Issue_RejectsInvalidDeviceFingerprint(string deviceId) =>
        Assert.Throws<ArgumentException>(() => OfflineMediaLicense.Issue(EntitlementId, StudentId,
            deviceId, PublicKey, NonceHash, TokenHash, IssuedAt, IssuedAt.AddDays(1)));

    [Fact]
    public void Revoke_IsIdempotentAndMakesLicenseUnusable()
    {
        var license = Create();
        var revokedAt = IssuedAt.AddDays(2);
        license.Revoke(revokedAt);
        license.Revoke(revokedAt.AddDays(1));
        Assert.Equal(revokedAt, license.RevokedAt);
        Assert.False(license.IsUsableAt(IssuedAt.AddDays(3)));
    }

    [Fact]
    public void Revoke_RejectsTimestampBeforeIssue() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Create().Revoke(IssuedAt.AddTicks(-1)));
}
