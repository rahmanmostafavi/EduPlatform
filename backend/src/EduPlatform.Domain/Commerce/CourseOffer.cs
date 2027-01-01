namespace EduPlatform.Domain.Commerce;

/// <summary>
/// Server-owned price and revenue-share terms for the currently published course version.
/// All amount fields are whole Toman values; CurrencyCode identifies the underlying currency.
/// </summary>
public sealed class CourseOffer
{
    private CourseOffer() { }

    private CourseOffer(
        Guid courseId, Guid courseVersionId, string currencyCode,
        long listPriceAmount, long discountAmount, int teacherRevenueShareBasisPoints,
        bool isAvailable, DateTimeOffset updatedAt)
    {
        CourseId = courseId;
        CourseVersionId = courseVersionId;
        CurrencyCode = currencyCode;
        ListPriceAmount = listPriceAmount;
        DiscountAmount = discountAmount;
        TeacherRevenueShareBasisPoints = teacherRevenueShareBasisPoints;
        IsAvailable = isAvailable;
        UpdatedAt = updatedAt;
    }

    public Guid CourseId { get; private set; }
    public Guid CourseVersionId { get; private set; }
    public string CurrencyCode { get; private set; } = "IRR";
    public long ListPriceAmount { get; private set; }
    public long DiscountAmount { get; private set; }
    public int TeacherRevenueShareBasisPoints { get; private set; }
    public bool IsAvailable { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>SQL Server rowversion used to reject stale concurrent offer updates.</summary>
    public byte[] RowVersion { get; private set; } = [];

    public static CourseOffer Create(
        Guid courseId, Guid courseVersionId, long listPriceToman, long discountToman,
        int teacherRevenueShareBasisPoints, DateTimeOffset now, bool isAvailable = true)
    {
        if (courseId == Guid.Empty) throw new ArgumentException("Course is required.", nameof(courseId));
        if (courseVersionId == Guid.Empty) throw new ArgumentException("Course version is required.", nameof(courseVersionId));
        if (listPriceToman <= 0) throw new ArgumentOutOfRangeException(nameof(listPriceToman));
        if (discountToman < 0 || discountToman > listPriceToman)
            throw new ArgumentOutOfRangeException(nameof(discountToman));
        if (teacherRevenueShareBasisPoints is < 0 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(teacherRevenueShareBasisPoints));
        return new CourseOffer(courseId, courseVersionId, "IRR", listPriceToman,
            discountToman, teacherRevenueShareBasisPoints, isAvailable, now);
    }

    public void UpdateTerms(
        Guid courseVersionId, long listPriceToman, long discountToman,
        int teacherRevenueShareBasisPoints, bool isAvailable, DateTimeOffset now)
    {
        if (courseVersionId == Guid.Empty) throw new ArgumentException("Course version is required.", nameof(courseVersionId));
        if (listPriceToman <= 0) throw new ArgumentOutOfRangeException(nameof(listPriceToman));
        if (discountToman < 0 || discountToman > listPriceToman)
            throw new ArgumentOutOfRangeException(nameof(discountToman));
        if (teacherRevenueShareBasisPoints is < 0 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(teacherRevenueShareBasisPoints));
        CourseVersionId = courseVersionId;
        ListPriceAmount = listPriceToman;
        DiscountAmount = discountToman;
        TeacherRevenueShareBasisPoints = teacherRevenueShareBasisPoints;
        IsAvailable = isAvailable;
        UpdatedAt = now;
    }
}
