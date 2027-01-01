using EduPlatform.Domain.Commerce;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class CourseOfferTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreatesOfferUsingWholeTomanAndSnapshotsCommercialTerms()
    {
        var courseId = Guid.NewGuid();
        var versionId = Guid.NewGuid();

        var offer = CourseOffer.Create(courseId, versionId, 1_250_000, 150_000, 8_000, Now);

        Assert.Equal(courseId, offer.CourseId);
        Assert.Equal(versionId, offer.CourseVersionId);
        Assert.Equal("IRR", offer.CurrencyCode);
        Assert.Equal(1_250_000, offer.ListPriceAmount);
        Assert.Equal(150_000, offer.DiscountAmount);
        Assert.Equal(8_000, offer.TeacherRevenueShareBasisPoints);
        Assert.True(offer.IsAvailable);
        Assert.Equal(Now, offer.UpdatedAt);
    }

    [Theory]
    [InlineData(0, 0, 5000)]
    [InlineData(1000, -1, 5000)]
    [InlineData(1000, 1001, 5000)]
    [InlineData(1000, 0, -1)]
    [InlineData(1000, 0, 10001)]
    public void RejectsInvalidCommercialTerms(long price, long discount, int share)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CourseOffer.Create(Guid.NewGuid(), Guid.NewGuid(), price, discount, share, Now));
    }

    [Fact]
    public void UpdatesOfferTermsWithoutChangingCourseIdentity()
    {
        var courseId = Guid.NewGuid();
        var offer = CourseOffer.Create(courseId, Guid.NewGuid(), 1_000, 100, 7_500, Now);
        var nextVersion = Guid.NewGuid();

        offer.UpdateTerms(nextVersion, 2_000, 250, 8_000, false, Now.AddDays(1));

        Assert.Equal(courseId, offer.CourseId);
        Assert.Equal(nextVersion, offer.CourseVersionId);
        Assert.Equal(2_000, offer.ListPriceAmount);
        Assert.Equal(250, offer.DiscountAmount);
        Assert.Equal(8_000, offer.TeacherRevenueShareBasisPoints);
        Assert.False(offer.IsAvailable);
        Assert.Equal(Now.AddDays(1), offer.UpdatedAt);
    }
}
