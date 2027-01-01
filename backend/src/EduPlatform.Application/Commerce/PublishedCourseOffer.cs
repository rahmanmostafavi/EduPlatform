namespace EduPlatform.Application.Commerce;

/// <summary>
/// Server-owned purchasable offer resolved from the current published course version.
/// This is never populated from student-submitted price, discount, or revenue-share fields.
/// Amounts are integer minor units; the canonical currency unit remains a product decision.
/// </summary>
public sealed record PublishedCourseOffer(
    Guid CourseId,
    Guid CourseVersionId,
    Guid TeacherId,
    string CourseTitle,
    int CourseVersionNumber,
    string CurrencyCode,
    long ListPriceAmount,
    long DiscountAmount,
    int TeacherRevenueShareBasisPoints,
    bool IsAvailable);
