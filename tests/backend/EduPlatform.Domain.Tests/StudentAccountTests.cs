using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class StudentAccountTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateStartsInPendingVerification()
    {
        var account = StudentAccount.Create("+989123456789", CreatedAt);

        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal("+989123456789", account.PhoneNumberE164);
        Assert.Equal(CreatedAt, account.CreatedAt);
        Assert.Equal(StudentAccountStatus.PendingVerification, account.Status);
    }

    [Theory]
    [InlineData("09123456789")]
    [InlineData("+98912345678")]
    [InlineData("+9891234567890")]
    [InlineData("+98912345678A")]
    public void CreateRejectsInvalidIranianMobileNumber(string phoneNumber)
    {
        Assert.Throws<ArgumentException>(() => StudentAccount.Create(phoneNumber, CreatedAt));
    }

    [Fact]
    public void VerifyPhoneActivatesPendingAccount()
    {
        var account = StudentAccount.Create("+989123456789", CreatedAt);

        account.VerifyPhone();

        Assert.Equal(StudentAccountStatus.Active, account.Status);
    }

    [Fact]
    public void ChangePhoneNumberPreservesAccountIdentityAndActiveStatus()
    {
        var account = StudentAccount.Create("+989123456789", CreatedAt);
        account.VerifyPhone();
        var accountId = account.Id;

        account.ChangePhoneNumber("+989123456780");

        Assert.Equal(accountId, account.Id);
        Assert.Equal("+989123456780", account.PhoneNumberE164);
        Assert.Equal(StudentAccountStatus.Active, account.Status);
    }

    [Fact]
    public void ChangePhoneNumberRejectsSameOrInvalidNumber()
    {
        var account = StudentAccount.Create("+989123456789", CreatedAt);
        account.VerifyPhone();

        Assert.Throws<ArgumentException>(() => account.ChangePhoneNumber("+989123456789"));
        Assert.Throws<ArgumentException>(() => account.ChangePhoneNumber("09123456789"));
    }

    [Fact]
    public void ChangePhoneNumberRequiresActiveAccount()
    {
        var account = StudentAccount.Create("+989123456789", CreatedAt);

        Assert.Throws<InvalidOperationException>(() => account.ChangePhoneNumber("+989123456780"));
    }

    [Fact]
    public void VerifyPhoneCannotActivateSuspendedAccount()
    {
        var account = StudentAccount.Create("+989123456789", CreatedAt);
        account.Suspend();

        Assert.Throws<InvalidOperationException>(account.VerifyPhone);
        Assert.Equal(StudentAccountStatus.Suspended, account.Status);
    }

    [Fact]
    public void SuspendIsIdempotent()
    {
        var account = StudentAccount.Create("+989123456789", CreatedAt);

        account.Suspend();
        account.Suspend();

        Assert.Equal(StudentAccountStatus.Suspended, account.Status);
    }
}
