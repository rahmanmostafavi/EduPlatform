using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class AdminAccountTests
{
    [Fact]
    public void CreateNormalizesUsernameAndRequiresMfaEnrollment()
    {
        var now = DateTimeOffset.UtcNow;
        var account = AdminAccount.Create("Admin", "pbkdf2$test", now);

        Assert.Equal("Admin", account.Username);
        Assert.Equal("ADMIN", account.NormalizedUsername);
        Assert.Equal(AdminAccountStatus.PendingMfaEnrollment, account.Status);
        Assert.Null(account.TotpSecretEncrypted);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("contains spaces")]
    [InlineData("invalid/name")]
    public void CreateRejectsInvalidUsername(string username)
    {
        Assert.Throws<ArgumentException>(() => AdminAccount.Create(username, "hash", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void TOTPEnrollmentActivatesAccountOnlyAfterSecretIsStored()
    {
        var now = DateTimeOffset.UtcNow;
        var account = AdminAccount.Create("admin", "hash", now);
        account.SetPendingTotpSecret("encrypted-secret", now.AddMinutes(1));

        Assert.Equal(AdminAccountStatus.PendingMfaEnrollment, account.Status);
        account.EnableTotp(now.AddMinutes(2));

        Assert.Equal(AdminAccountStatus.Active, account.Status);
        Assert.Equal("encrypted-secret", account.TotpSecretEncrypted);
        Assert.Equal(now.AddMinutes(2), account.TotpEnabledAt);
    }

    [Fact]
    public void CannotActivateWithoutPendingTotpSecretOrReEnrollAfterActivation()
    {
        var now = DateTimeOffset.UtcNow;
        var account = AdminAccount.Create("admin", "hash", now);

        Assert.Throws<InvalidOperationException>(() => account.EnableTotp(now));
        account.SetPendingTotpSecret("encrypted-secret", now);
        account.EnableTotp(now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => account.EnableTotp(now.AddMinutes(2)));
    }

    [Fact]
    public void RecoveryCodeCanOnlyBeConsumedOnce()
    {
        var code = AdminRecoveryCode.Create(Guid.NewGuid(), "sha256-hash", DateTimeOffset.UtcNow);
        var now = DateTimeOffset.UtcNow;

        Assert.True(code.Consume(now));
        Assert.False(code.Consume(now.AddMinutes(1)));
        Assert.Equal(now, code.ConsumedAt);
    }

    [Fact]
    public void AdminSessionRotatesOnlyCurrentTokenAndExpiresByInactivity()
    {
        var now = DateTimeOffset.UtcNow;
        var session = AdminSession.Create(Guid.NewGuid(), new string('A', 64), now, now.AddDays(30), "desktop");

        Assert.True(session.IsUsable(now, TimeSpan.FromDays(30)));
        session.RotateRefreshToken(new string('A', 64), new string('B', 64), now.AddMinutes(1), TimeSpan.FromDays(30));
        Assert.Equal(new string('B', 64), session.RefreshTokenHash);
        Assert.False(session.IsUsable(now.AddDays(31), TimeSpan.FromDays(30)));
    }

    [Fact]
    public void AdminSessionRejectsDeviceLabelsLongerThanStorageLimit()
    {
        var now = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AdminSession.Create(Guid.NewGuid(), new string('A', 64), now, now.AddDays(30), new string('x', 121)));
    }

    [Fact]
    public void AdminSessionIsExpiredAtTheExactRefreshExpiryBoundary()
    {
        var now = DateTimeOffset.UtcNow;
        var session = AdminSession.Create(Guid.NewGuid(), new string('A', 64), now, now.AddDays(30), null);

        Assert.True(session.IsUsable(now.AddDays(30).AddTicks(-1), TimeSpan.FromDays(30)));
        Assert.False(session.IsUsable(now.AddDays(30), TimeSpan.FromDays(30)));
    }

    [Fact]
    public void AdminSessionIsExpiredAtTheExactInactivityBoundary()
    {
        var now = DateTimeOffset.UtcNow;
        var session = AdminSession.Create(Guid.NewGuid(), new string('A', 64), now, now.AddDays(60), null);

        Assert.True(session.IsUsable(now.AddDays(30).AddTicks(-1), TimeSpan.FromDays(30)));
        Assert.False(session.IsUsable(now.AddDays(30), TimeSpan.FromDays(30)));
    }
}
