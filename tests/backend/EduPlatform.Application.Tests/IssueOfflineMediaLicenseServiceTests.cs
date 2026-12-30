using EduPlatform.Application.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class IssueOfflineMediaLicenseServiceTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task IssueOrRenew_CreatesOpaqueTokenAndRequestsTwoDevicePolicy()
    {
        var repository = new FakeRepository { Accept = true };
        var service = new IssueOfflineMediaLicenseService(repository, new FixedTimeProvider(Now));
        var entitlementId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var grant = await service.IssueOrRenewAsync(
            studentId, entitlementId, "android-installation-1", CancellationToken.None);

        Assert.NotNull(grant);
        Assert.Equal("android-installation-1", grant.DeviceId);
        Assert.Equal(Now, grant.IssuedAt);
        Assert.Equal(Now.AddDays(180), grant.ExpiresAt);
        Assert.Equal(2, repository.MaximumActiveDevices);
        Assert.Equal(studentId, repository.License!.StudentAccountId);
        Assert.Equal(entitlementId, repository.License.CourseEntitlementId);
        Assert.NotEqual(repository.License.LicenseTokenHash, grant.LicenseToken);
        Assert.Equal(64, repository.License.LicenseTokenHash.Length);
        Assert.DoesNotContain("=", grant.LicenseToken);
    }

    [Fact]
    public async Task IssueOrRenew_ReturnsNullWhenRepositoryRejectsOwnershipOrDeviceLimit()
    {
        var repository = new FakeRepository { Accept = false };
        var service = new IssueOfflineMediaLicenseService(repository, new FixedTimeProvider(Now));

        var grant = await service.IssueOrRenewAsync(
            Guid.NewGuid(), Guid.NewGuid(), "android-installation-1", CancellationToken.None);

        Assert.Null(grant);
    }

    [Theory]
    [InlineData("", "device")]
    [InlineData("not-empty", "")]
    public async Task IssueOrRenew_RejectsEmptyIdentifiers(string student, string device)
    {
        var repository = new FakeRepository { Accept = true };
        var service = new IssueOfflineMediaLicenseService(repository, new FixedTimeProvider(Now));
        var studentId = student.Length == 0 ? Guid.Empty : Guid.NewGuid();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.IssueOrRenewAsync(studentId, Guid.NewGuid(), device, CancellationToken.None));
        Assert.Null(repository.License);
    }

    private sealed class FakeRepository : IOfflineMediaLicenseRepository
    {
        public bool Accept { get; init; }
        public OfflineMediaLicense? License { get; private set; }
        public int MaximumActiveDevices { get; private set; }

        public Task<bool> IssueOrRenewAsync(
            EduPlatform.Domain.Commerce.OfflineMediaLicense license,
            int maximumActiveDevices,
            DateTimeOffset now,
            CancellationToken cancellationToken)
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
