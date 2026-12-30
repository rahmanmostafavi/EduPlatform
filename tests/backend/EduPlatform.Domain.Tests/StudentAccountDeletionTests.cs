using EduPlatform.Domain.Identity;
using Xunit;
namespace EduPlatform.Domain.Tests;
public sealed class StudentAccountDeletionTests
{
    [Fact]
    public void DeleteActiveAccountRecordsTimestampAndBlocksFurtherActivationOrMutation()
    {
        var created = DateTimeOffset.Parse("2026-12-29T00:00:00Z");
        var deleted = created.AddDays(1);
        var account = StudentAccount.Create("+989123456789", created);
        account.VerifyPhone(); account.MarkDeleted(deleted);
        Assert.Equal(StudentAccountStatus.Deleted, account.Status);
        Assert.Equal(deleted, account.DeletedAt);
        Assert.Throws<InvalidOperationException>(account.VerifyPhone);
        Assert.Throws<InvalidOperationException>(() => account.ChangePhoneNumber("+989123456780"));
        Assert.Throws<InvalidOperationException>(() => account.MarkDeleted(deleted.AddSeconds(1)));
    }
    [Fact]
    public void DeleteRequiresActiveAccountAndNonEarlierTimestamp()
    {
        var created = DateTimeOffset.Parse("2026-12-29T00:00:00Z");
        var account = StudentAccount.Create("+989123456789", created);
        Assert.Throws<InvalidOperationException>(() => account.MarkDeleted(created));
        account.VerifyPhone();
        Assert.Throws<ArgumentOutOfRangeException>(() => account.MarkDeleted(created.AddTicks(-1)));
        Assert.Equal(StudentAccountStatus.Active, account.Status);
        Assert.Null(account.DeletedAt);
    }
}
