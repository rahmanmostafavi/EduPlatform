using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class CoursePurchaseTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
    private static CoursePurchase Create(long listPrice = 1_000_000, long discount = 100_000, int share = 8_000) =>
        CoursePurchase.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Mathematics Grade 7", 3, "irr", listPrice, discount, share, CreatedAt);

    [Fact]
    public void CreateSnapshotsStudentCourseVersionDiscountAndTeacherShare()
    {
        var studentId = Guid.NewGuid();
        var courseId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var purchase = CoursePurchase.Create(studentId, courseId, versionId, teacherId,
            "  Mathematics Grade 7  ", 2, "irr", 1_000_000, 150_000, 7_000, CreatedAt);

        Assert.Equal(studentId, purchase.StudentAccountId);
        Assert.Equal(courseId, purchase.CourseId);
        Assert.Equal(versionId, purchase.CourseVersionId);
        Assert.Equal(teacherId, purchase.TeacherId);
        Assert.Equal("Mathematics Grade 7", purchase.CourseTitle);
        Assert.Equal(2, purchase.CourseVersionNumber);
        Assert.Equal("IRR", purchase.CurrencyCode);
        Assert.Equal(1_000_000, purchase.ListPriceAmount);
        Assert.Equal(150_000, purchase.DiscountAmount);
        Assert.Equal(850_000, purchase.AmountDue);
        Assert.Equal(7_000, purchase.TeacherRevenueShareBasisPoints);
        Assert.Equal(CoursePurchaseStatus.PendingPayment, purchase.Status);
        Assert.False(purchase.GrantsCourseEntitlement);
    }

    [Fact]
    public void CreateRejectsInvalidIdentifiersPricesDiscountsCurrencyAndShare()
    {
        Assert.Throws<ArgumentException>(() => CoursePurchase.Create(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "Course", 1, "IRR", 100, 0, 8_000, CreatedAt));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(listPrice: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(listPrice: 100, discount: 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(listPrice: 100, discount: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(share: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(share: 10_001));
        Assert.Throws<ArgumentException>(() => CoursePurchase.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "Course", 1, "TOMAN", 100, 0, 8_000, CreatedAt));
    }

    [Fact]
    public void VerifiedPaymentAllocatesNetRevenueUsingFrozenShareAndExactRemainder()
    {
        var purchase = Create(share: 8_000);
        purchase.ConfirmVerifiedPayment("Gateway-A", "txn-123", "IRR", 900_000, 20_001, CreatedAt.AddMinutes(2));

        Assert.Equal(879_999, purchase.NetRevenueAfterGatewayFeeAmount);
        Assert.Equal(703_999, purchase.TeacherRevenueShareAmount);
        Assert.Equal(176_000, purchase.PlatformRevenueShareAmount);
        Assert.Equal(purchase.NetRevenueAfterGatewayFeeAmount,
            purchase.TeacherRevenueShareAmount + purchase.PlatformRevenueShareAmount);
        Assert.Equal(CoursePurchaseStatus.Paid, purchase.Status);
        Assert.Equal(20_001, purchase.GatewayFeeAmount);
    }

    [Fact]
    public void RevenueAllocationUsesZeroAndFullTeacherShareBoundaries()
    {
        var noTeacherShare = Create(share: 0);
        noTeacherShare.ConfirmVerifiedPayment("gateway-a", "txn-0", "IRR", 900_000, 20_000, CreatedAt);
        Assert.Equal(0, noTeacherShare.TeacherRevenueShareAmount);
        Assert.Equal(880_000, noTeacherShare.PlatformRevenueShareAmount);

        var fullTeacherShare = Create(share: 10_000);
        fullTeacherShare.ConfirmVerifiedPayment("gateway-a", "txn-100", "IRR", 900_000, 20_000, CreatedAt);
        Assert.Equal(880_000, fullTeacherShare.TeacherRevenueShareAmount);
        Assert.Equal(0, fullTeacherShare.PlatformRevenueShareAmount);
    }

    [Fact]
    public void RevenueAllocationIsUnavailableBeforeVerifiedPayment()
    {
        var purchase = Create();
        Assert.Null(purchase.NetRevenueAfterGatewayFeeAmount);
        Assert.Null(purchase.TeacherRevenueShareAmount);
        Assert.Null(purchase.PlatformRevenueShareAmount);
    }

    [Fact]
    public void RepeatingSameVerifiedPaymentIsIdempotent()
    {
        var purchase = Create();
        purchase.ConfirmVerifiedPayment("gateway-a", "txn-123", "IRR", 900_000, 20_000, CreatedAt);
        purchase.ConfirmVerifiedPayment("GATEWAY-A", "txn-123", "IRR", 900_000, 20_000, CreatedAt.AddMinutes(1));
        Assert.Equal(CoursePurchaseStatus.Paid, purchase.Status);
        Assert.Equal(CreatedAt, purchase.CompletedAt);
    }

    [Fact]
    public void DifferentPaymentCannotBeAppliedToAlreadyPaidPurchase()
    {
        var purchase = Create();
        purchase.ConfirmVerifiedPayment("gateway-a", "txn-123", "IRR", 900_000, 20_000, CreatedAt);
        Assert.Throws<InvalidOperationException>(() =>
            purchase.ConfirmVerifiedPayment("gateway-a", "txn-456", "IRR", 900_000, 20_000, CreatedAt));
    }

    [Fact]
    public void PaymentCurrencyAndAmountMustExactlyMatchPurchase()
    {
        var purchase = Create();
        Assert.Throws<InvalidOperationException>(() =>
            purchase.ConfirmVerifiedPayment("gateway-a", "txn-123", "TOMAN", 900_000, 20_000, CreatedAt));
        Assert.Throws<InvalidOperationException>(() =>
            purchase.ConfirmVerifiedPayment("gateway-a", "txn-123", "IRR", 899_999, 20_000, CreatedAt));
        Assert.Equal(CoursePurchaseStatus.PendingPayment, purchase.Status);
        Assert.False(purchase.GrantsCourseEntitlement);
    }

    [Fact]
    public void FullyDiscountedPurchaseCanCompleteWithoutGatewayPayment()
    {
        var purchase = Create(listPrice: 500_000, discount: 500_000);
        Assert.Equal(CoursePurchaseStatus.PendingCompletion, purchase.Status);
        purchase.CompleteWithoutPayment(CreatedAt.AddMinutes(1));
        Assert.Equal(CoursePurchaseStatus.CompletedWithoutPayment, purchase.Status);
        Assert.True(purchase.GrantsCourseEntitlement);
        Assert.Null(purchase.NetRevenueAfterGatewayFeeAmount);
    }

    [Fact]
    public void PurchaseWithAmountDueCannotCompleteWithoutPayment()
    {
        Assert.Throws<InvalidOperationException>(() => Create().CompleteWithoutPayment(CreatedAt));
    }

    [Fact]
    public void CancelledPurchaseCannotBePaidOrGrantEntitlement()
    {
        var purchase = Create();
        purchase.Cancel();
        Assert.Throws<InvalidOperationException>(() =>
            purchase.ConfirmVerifiedPayment("gateway-a", "txn-123", "IRR", 900_000, 20_000, CreatedAt));
        Assert.False(purchase.GrantsCourseEntitlement);
        Assert.Equal(CoursePurchaseStatus.Cancelled, purchase.Status);
    }
}
