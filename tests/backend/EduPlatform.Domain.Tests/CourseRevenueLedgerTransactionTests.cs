using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class CourseRevenueLedgerTransactionTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private static CoursePurchase PaidPurchase(int teacherShare = 8_000, long fee = 20_000)
    {
        var purchase = CoursePurchase.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Mathematics Grade 7", 1, "IRR", 1_000_000, 100_000, teacherShare, Now);
        purchase.ConfirmVerifiedPayment("test-gateway", $"txn-{Guid.NewGuid():N}",
            "IRR", 900_000, fee, Now.AddMinutes(1));
        return purchase;
    }

    [Fact]
    public void AllocatesNetRevenueIntoBalancedDebitAndCreditLines()
    {
        var purchase = PaidPurchase(fee: 20_001);
        var ledger = CourseRevenueLedgerTransaction.AllocateVerifiedPayment(purchase, Now.AddMinutes(2));

        Assert.Equal(purchase.Id, ledger.CoursePurchaseId);
        Assert.Equal($"course-payment:{purchase.Id:N}", ledger.SourceReference);
        Assert.Equal("IRR", ledger.CurrencyCode);
        Assert.Equal(900_000, ledger.GrossAmount);
        Assert.Equal(20_001, ledger.GatewayFeeAmount);
        Assert.Equal(879_999, ledger.NetAmount);
        Assert.Equal(Now.AddMinutes(2), ledger.PostedAt);
        Assert.Equal(3, ledger.Lines.Count);

        var debit = Assert.Single(ledger.Lines, line => line.Direction == LedgerEntryDirection.Debit);
        Assert.Equal("course-revenue-clearing", debit.AccountCode);
        Assert.Equal(879_999, debit.Amount);

        var teacher = Assert.Single(ledger.Lines, line => line.AccountCode == "teacher-payable");
        Assert.Equal(LedgerEntryDirection.Credit, teacher.Direction);
        Assert.Equal(703_999, teacher.Amount);

        var platform = Assert.Single(ledger.Lines, line => line.AccountCode == "platform-revenue");
        Assert.Equal(LedgerEntryDirection.Credit, platform.Direction);
        Assert.Equal(176_000, platform.Amount);

        Assert.Equal(ledger.Lines.Where(x => x.Direction == LedgerEntryDirection.Debit).Sum(x => x.Amount),
            ledger.Lines.Where(x => x.Direction == LedgerEntryDirection.Credit).Sum(x => x.Amount));
        Assert.All(ledger.Lines, line => Assert.Equal(ledger.Id, line.TransactionId));
    }

    [Theory]
    [InlineData(0, 880_000, 0)]
    [InlineData(10_000, 0, 880_000)]
    public void SupportsZeroAndFullTeacherShare(int share, long expectedPlatform, long expectedTeacher)
    {
        var ledger = CourseRevenueLedgerTransaction.AllocateVerifiedPayment(PaidPurchase(share), Now);
        Assert.Equal(expectedTeacher, Assert.Single(ledger.Lines, x => x.AccountCode == "teacher-payable").Amount);
        Assert.Equal(expectedPlatform, Assert.Single(ledger.Lines, x => x.AccountCode == "platform-revenue").Amount);
    }

    [Fact]
    public void RejectsPurchaseThatIsNotPaid()
    {
        var purchase = CoursePurchase.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Mathematics Grade 7", 1, "IRR", 900_000, 0, 8_000, Now);
        Assert.Throws<InvalidOperationException>(() =>
            CourseRevenueLedgerTransaction.AllocateVerifiedPayment(purchase, Now));
    }

    [Fact]
    public void RejectsNullPurchase()
    {
        Assert.Throws<ArgumentNullException>(() =>
            CourseRevenueLedgerTransaction.AllocateVerifiedPayment(null!, Now));
    }
}
