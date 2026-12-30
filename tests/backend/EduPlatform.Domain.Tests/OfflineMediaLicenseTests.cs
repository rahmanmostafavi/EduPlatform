using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class OfflineMediaLicenseTests
{
    private static readonly Guid EntitlementId = Guid.NewGuid();
    private static readonly Guid StudentId = Guid.NewGuid();
    private const string TokenHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly DateTimeOffset IssuedAt = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Issue_CreatesDeviceBoundLicenseWithMaximum180DayValidity()
    {
        var expiresAt = IssuedAt.AddDays(180);

        var license = OfflineMediaLicense.Issue(
            EntitlementId, StudentId, "android-device-01", TokenHash, IssuedAt, expiresAt);

        Assert.Equal(EntitlementId, license.CourseEntitlementId);
        Assert.Equal(StudentId, license.StudentAccountId);
        Assert.Equal("android-device-01", license.DeviceId);
        Assert.Equal(TokenHash, license.LicenseTokenHash);
        Assert.Null(license.RevokedAt);
        Assert.True(license.IsUsableAt(IssuedAt));
        Assert.False(license.IsUsableAt(expiresAt));
    }

    [Fact]
    public void Issue_RejectsValidityLongerThan180Days()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OfflineMediaLicense.Issue(
                EntitlementId, StudentId, "device", TokenHash, IssuedAt, IssuedAt.AddDays(180).AddTicks(1)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("device")]
    public void Issue_RejectsMissingOrInvalidTokenHash(string hash)
    {
        Assert.Throws<ArgumentException>(() =>
            OfflineMediaLicense.Issue(
                EntitlementId, StudentId, "device", hash, IssuedAt, IssuedAt.AddDays(1)));
    }

    [Fact]
    public void Revoke_IsIdempotentAndMakesLicenseUnusable()
    {
        var license = OfflineMediaLicense.Issue(
            EntitlementId, StudentId, "device", TokenHash, IssuedAt, IssuedAt.AddDays(10));
        var revokedAt = IssuedAt.AddDays(2);

        license.Revoke(revokedAt);
        license.Revoke(revokedAt.AddDays(1));

        Assert.Equal(revokedAt, license.RevokedAt);
        Assert.False(license.IsUsableAt(IssuedAt.AddDays(3)));
    }

    [Fact]
    public void Revoke_RejectsTimestampBeforeIssue()
    {
        var license = OfflineMediaLicense.Issue(
            EntitlementId, StudentId, "device", TokenHash, IssuedAt, IssuedAt.AddDays(10));

        Assert.Throws<ArgumentOutOfRangeException>(() => license.Revoke(IssuedAt.AddTicks(-1)));
    }
}
