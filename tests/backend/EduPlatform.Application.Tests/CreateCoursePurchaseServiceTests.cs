using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Application.Tests;

public sealed class CreateCoursePurchaseServiceTests
{
    private const string ValidKey = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMN0123456789_-abc";
    [Fact]
    public async Task CreatesPurchaseUsingServerOfferAndIgnoresClientPricingBecauseNoPricingIsAccepted()
    {
        var offer = CreateOffer(listPrice: 10_000, discount: 2_000);
        var offers = new FakeOfferRepository(offer);
        var purchases = new FakePurchaseRepository();
        var service = new CreateCoursePurchaseService(offers, purchases, TimeProvider.System);
        var studentId = Guid.NewGuid();

        var purchase = await service.CreateAsync(studentId, offer.CourseId, ValidKey, CancellationToken.None);

        Assert.Equal(studentId, purchase.StudentAccountId);
        Assert.Equal(10_000, purchase.ListPriceAmount);
        Assert.Equal(2_000, purchase.DiscountAmount);
        Assert.Equal(8_000, purchase.AmountDue);
        Assert.Equal(CoursePurchaseStatus.PendingPayment, purchase.Status);
        Assert.Same(purchase, Assert.Single(purchases.Items));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("contains spaces and punctuation!")]
    public async Task RejectsMissingOrMalformedIdempotencyKeyBeforeOfferLookup(string? key)
    {
        var offer = CreateOffer(listPrice: 10_000, discount: 0);
        var offers = new FakeOfferRepository(offer);
        var purchases = new FakePurchaseRepository();
        var service = new CreateCoursePurchaseService(offers, purchases, TimeProvider.System);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(Guid.NewGuid(), offer.CourseId, key, CancellationToken.None));

        Assert.Equal(0, offers.LookupCount);
        Assert.Empty(purchases.Items);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RejectsMissingAuthenticatedStudentOrCourseBeforeAnyRepositoryAccess(
        bool missingStudentId, bool missingCourseId)
    {
        var offer = CreateOffer(listPrice: 10_000, discount: 0);
        var offers = new FakeOfferRepository(offer);
        var purchases = new FakePurchaseRepository();
        var service = new CreateCoursePurchaseService(offers, purchases, TimeProvider.System);

        var studentId = missingStudentId ? Guid.Empty : Guid.NewGuid();
        var courseId = missingCourseId ? Guid.Empty : offer.CourseId;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(studentId, courseId, ValidKey, CancellationToken.None));

        Assert.Equal(0, offers.LookupCount);
        Assert.Empty(purchases.Items);
    }

    [Fact]
    public async Task FullyDiscountedOfferGrantsEntitlementWithoutGatewayPayment()
    {
        var offer = CreateOffer(listPrice: 10_000, discount: 10_000);
        var purchases = new FakePurchaseRepository();
        var service = new CreateCoursePurchaseService(
            new FakeOfferRepository(offer), purchases, TimeProvider.System);

        var purchase = await service.CreateAsync(Guid.NewGuid(), offer.CourseId, ValidKey, CancellationToken.None);

        Assert.Equal(CoursePurchaseStatus.CompletedWithoutPayment, purchase.Status);
        Assert.True(purchase.GrantsCourseEntitlement);
    }

    [Fact]
    public async Task RejectsExistingEntitlementOrIncompletePurchase()
    {
        var offer = CreateOffer(listPrice: 10_000, discount: 0);
        var purchases = new FakePurchaseRepository { HasExisting = true };
        var service = new CreateCoursePurchaseService(
            new FakeOfferRepository(offer), purchases, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(Guid.NewGuid(), offer.CourseId, ValidKey, CancellationToken.None));
        Assert.Empty(purchases.Items);
    }

    [Fact]
    public async Task RejectsUnavailableOffer()
    {
        var offer = CreateOffer(listPrice: 10_000, discount: 0) with { IsAvailable = false };
        var purchases = new FakePurchaseRepository();
        var service = new CreateCoursePurchaseService(
            new FakeOfferRepository(offer), purchases, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(Guid.NewGuid(), offer.CourseId, ValidKey, CancellationToken.None));
        Assert.Empty(purchases.Items);
    }

    private static PublishedCourseOffer CreateOffer(long listPrice, long discount) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ریاضی هفتم", 1,
            "XXX", listPrice, discount, 8_000, true);

    private sealed class FakeOfferRepository(PublishedCourseOffer offer) : ICourseOfferRepository
    {
        public int LookupCount { get; private set; }

        public Task<PublishedCourseOffer?> GetCurrentOfferAsync(Guid courseId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LookupCount++;
            return Task.FromResult<PublishedCourseOffer?>(courseId == offer.CourseId ? offer : null);
        }
    }

    private sealed class FakePurchaseRepository : ICoursePurchaseRepository
    {
        public List<CoursePurchase> Items { get; } = [];
        public bool HasExisting { get; init; }

        public Task<bool> HasEntitlementOrOpenPurchaseAsync(
            Guid studentAccountId, Guid courseId, Guid courseVersionId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(HasExisting);
        }

        public Task<CoursePurchase?> GetExistingIdempotentAsync(
            Guid studentAccountId, Guid courseId, byte[] keyHash, byte[] requestFingerprint,
            DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult<CoursePurchase?>(null);

        public Task<CoursePurchase> CreateIdempotentlyAsync(
            CoursePurchase purchase, byte[] keyHash, byte[] requestFingerprint,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (HasExisting)
                throw new InvalidOperationException("A purchase or entitlement for this course version already exists.");
            Items.Add(purchase);
            return Task.FromResult(purchase);
        }

        public Task AddAsync(CoursePurchase purchase, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Items.Add(purchase);
            return Task.CompletedTask;
        }
    }
}

