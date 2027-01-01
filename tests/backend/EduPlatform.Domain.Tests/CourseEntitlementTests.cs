using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class CourseEntitlementTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    private static CoursePurchase CreatePurchase(long listPrice = 1_000, long discount = 0) =>
        CoursePurchase.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Mathematics Grade 7", 1, "IRR", listPrice, discount, 8_000, CreatedAt);

    [Fact]
    public void PaidPurchaseCanGrantEntitlementWithMatchingOwnershipAndVersion()
    {
        var purchase = CreatePurchase();
        purchase.ConfirmVerifiedPayment("gateway-a", "txn-1", "IRR", 1_000, 10, CreatedAt.AddMinutes(1));
        var entitlement = CourseEntitlement.Grant(purchase, CreatedAt.AddMinutes(2));

        Assert.Equal(purchase.Id, entitlement.CoursePurchaseId);
        Assert.Equal(purchase.StudentAccountId, entitlement.StudentAccountId);
        Assert.Equal(purchase.CourseId, entitlement.CourseId);
        Assert.Equal(purchase.CourseVersionId, entitlement.CourseVersionId);
        Assert.Equal(CreatedAt.AddMinutes(2), entitlement.GrantedAt);
    }

    [Fact]
    public void FullyDiscountedCompletedPurchaseCanGrantEntitlement()
    {
        var purchase = CreatePurchase(discount: 1_000);
        purchase.CompleteWithoutPayment(CreatedAt.AddMinutes(1));
        var entitlement = CourseEntitlement.Grant(purchase, CreatedAt.AddMinutes(2));

        Assert.Equal(purchase.Id, entitlement.CoursePurchaseId);
        Assert.Equal(purchase.StudentAccountId, entitlement.StudentAccountId);
    }

    [Fact]
    public void PendingOrCancelledPurchaseCannotGrantEntitlement()
    {
        var pending = CreatePurchase();
        Assert.Throws<InvalidOperationException>(() => CourseEntitlement.Grant(pending, CreatedAt));
        var cancelled = CreatePurchase();
        cancelled.Cancel();
        Assert.Throws<InvalidOperationException>(() => CourseEntitlement.Grant(cancelled, CreatedAt));
    }

    [Fact]
    public void NullPurchaseIsRejected() =>
        Assert.Throws<ArgumentNullException>(() => CourseEntitlement.Grant(null!, CreatedAt));
}
