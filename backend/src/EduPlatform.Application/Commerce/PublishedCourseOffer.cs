namespace EduPlatform.Application.Commerce;

/// <summary>
/// Server-owned purchasable offer resolved from the current published course version.
/// This is never populated from student-submitted price, discount, or revenue-share fields.
/// V1 amounts are whole Toman values. CurrencyCode identifies the underlying currency (IRR),
/// not the denomination of these integer amount fields; gateway conversion belongs at the provider boundary.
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
