using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class TeacherAccountTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateUsesTeacherProfileIdAndStartsPendingVerification()
    {
        var profileId = Guid.NewGuid();

        var account = TeacherAccount.Create(profileId, "+989123456789", CreatedAt);

        Assert.Equal(profileId, account.Id);
        Assert.Equal("+989123456789", account.PhoneNumberE164);
        Assert.Equal(CreatedAt, account.CreatedAt);
        Assert.Equal(TeacherAccountStatus.PendingVerification, account.Status);
    }

    [Fact]
    public void CreateRejectsEmptyProfileId()
    {
        Assert.Throws<ArgumentException>(() =>
            TeacherAccount.Create(Guid.Empty, "+989123456789", CreatedAt));
    }

    [Theory]
    [InlineData("09123456789")]
    [InlineData("+98912345678")]
    [InlineData("+9891234567890")]
    [InlineData("+98912345678A")]
    public void CreateRejectsInvalidIranianMobileNumber(string phoneNumber)
    {
        Assert.Throws<ArgumentException>(() =>
            TeacherAccount.Create(Guid.NewGuid(), phoneNumber, CreatedAt));
    }

    [Fact]
    public void VerifyPhoneActivatesPendingAccount()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", CreatedAt);

        account.VerifyPhone();

        Assert.Equal(TeacherAccountStatus.Active, account.Status);
    }

    [Fact]
    public void SuspendedAccountCannotBeActivated()
    {
        var account = TeacherAccount.Create(Guid.NewGuid(), "+989123456789", CreatedAt);
        account.Suspend();

        Assert.Throws<InvalidOperationException>(account.VerifyPhone);
        Assert.Equal(TeacherAccountStatus.Suspended, account.Status);
    }
}
