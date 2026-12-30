namespace EduPlatform.Application.Commerce;

/// <summary>
/// Reads the authoritative, currently purchasable offer for a course.
/// The implementation must return only a non-archived course with a published version.
/// </summary>
public interface ICourseOfferRepository
{
    Task<PublishedCourseOffer?> GetCurrentOfferAsync(
        Guid courseId,
        CancellationToken cancellationToken);
}
