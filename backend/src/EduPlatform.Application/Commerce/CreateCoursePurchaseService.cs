using EduPlatform.Domain.Commerce;

namespace EduPlatform.Application.Commerce;

/// <summary>
/// Creates purchases from a server-resolved published offer. Student identity must be supplied
/// by the authenticated API boundary, never copied from an untrusted request body.
/// </summary>
public sealed class CreateCoursePurchaseService(
    ICourseOfferRepository offers,
    ICoursePurchaseRepository purchases,
    TimeProvider timeProvider)
{
    public async Task<CoursePurchase> CreateAsync(
        Guid authenticatedStudentAccountId,
        Guid courseId,
        CancellationToken cancellationToken)
    {
        if (authenticatedStudentAccountId == Guid.Empty)
            throw new ArgumentException("An authenticated student account is required.", nameof(authenticatedStudentAccountId));
        if (courseId == Guid.Empty)
            throw new ArgumentException("A course is required.", nameof(courseId));

        var offer = await offers.GetCurrentOfferAsync(courseId, cancellationToken)
            ?? throw new KeyNotFoundException("A purchasable published course was not found.");

        if (!offer.IsAvailable)
            throw new InvalidOperationException("This course is not currently available for purchase.");

        if (offer.CourseId != courseId)
            throw new InvalidOperationException("The resolved offer does not match the requested course.");

        var alreadyOwnedOrPending = await purchases.HasEntitlementOrOpenPurchaseAsync(
            authenticatedStudentAccountId,
            offer.CourseId,
            offer.CourseVersionId,
            cancellationToken);

        if (alreadyOwnedOrPending)
            throw new InvalidOperationException("The student already owns this course version or has an incomplete purchase.");

        var now = timeProvider.GetUtcNow();
        var purchase = CoursePurchase.Create(
            authenticatedStudentAccountId,
            offer.CourseId,
            offer.CourseVersionId,
            offer.TeacherId,
            offer.CourseTitle,
            offer.CourseVersionNumber,
            offer.CurrencyCode,
            offer.ListPriceAmount,
            offer.DiscountAmount,
            now);

        if (purchase.Status == CoursePurchaseStatus.PendingCompletion)
            purchase.CompleteWithoutPayment(now);

        await purchases.AddAsync(purchase, cancellationToken);
        return purchase;
    }
}
