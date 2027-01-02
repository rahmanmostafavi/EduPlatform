using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Commerce;

/// <summary>Resolves only the configured offer for a course's current published version.</summary>
public sealed class CourseOfferRepository(EduPlatformDbContext dbContext) : ICourseOfferRepository
{
    public Task<PublishedCourseOffer?> GetCurrentOfferAsync(
        Guid courseId, CancellationToken cancellationToken)
    {
        if (courseId == Guid.Empty)
            throw new ArgumentException("A course identifier is required.", nameof(courseId));

        return (
            from offer in dbContext.CourseOffers.AsNoTracking()
            join course in dbContext.Courses.AsNoTracking() on offer.CourseId equals course.Id
            join version in dbContext.CourseVersions.AsNoTracking() on offer.CourseVersionId equals version.Id
            where offer.CourseId == courseId
                && offer.IsAvailable
                && !course.IsArchived
                && course.CurrentPublishedVersionId == version.Id
                && version.Status == CourseVersionStatus.Published
            select new PublishedCourseOffer(
                course.Id,
                version.Id,
                course.OwnerTeacherId,
                version.Title,
                version.VersionNumber,
                offer.CurrencyCode,
                offer.ListPriceAmount,
                offer.DiscountAmount,
                offer.TeacherRevenueShareBasisPoints,
                offer.IsAvailable))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
