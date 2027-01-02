namespace EduPlatform.Domain.Commerce;

/// <summary>
/// Immutable-at-purchase snapshot of one student's purchase of one published course version.
/// V1 amount fields are whole Toman values even though CurrencyCode is IRR.
/// Payment confirmation receives provider amounts normalized to Toman by the payment adapter.
/// </summary>
public sealed class CoursePurchase
{
    private CoursePurchase() { }

    private CoursePurchase(
        Guid id, Guid studentAccountId, Guid courseId, Guid courseVersionId, Guid teacherId,
        string courseTitle, int courseVersionNumber, string currencyCode,
        long listPriceAmount, long discountAmount, int teacherRevenueShareBasisPoints,
        DateTimeOffset createdAt)
    {
        Id = id;
        StudentAccountId = studentAccountId;
        CourseId = courseId;
        CourseVersionId = courseVersionId;
        TeacherId = teacherId;
        CourseTitle = courseTitle;
        CourseVersionNumber = courseVersionNumber;
        CurrencyCode = currencyCode;
        ListPriceAmount = listPriceAmount;
        DiscountAmount = discountAmount;
        AmountDue = listPriceAmount - discountAmount;
        TeacherRevenueShareBasisPoints = teacherRevenueShareBasisPoints;
        CreatedAt = createdAt;
        Status = AmountDue == 0 ? CoursePurchaseStatus.PendingCompletion : CoursePurchaseStatus.PendingPayment;
    }

    public Guid Id { get; private set; }
    public Guid StudentAccountId { get; private set; }
    public Guid CourseId { get; private set; }
    public Guid CourseVersionId { get; private set; }
    public Guid TeacherId { get; private set; }
    public string CourseTitle { get; private set; } = null!;
    public int CourseVersionNumber { get; private set; }
    public string CurrencyCode { get; private set; } = null!;
    public long ListPriceAmount { get; private set; }
    public long DiscountAmount { get; private set; }
    public long AmountDue { get; private set; }
    /// <summary>Teacher share in basis points (100 = 1%, 10,000 = 100%), frozen at purchase time.</summary>
    public int? TeacherRevenueShareBasisPoints { get; private set; }
    public CoursePurchaseStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? PaymentProviderCode { get; private set; }
    public string? ProviderTransactionReference { get; private set; }
    public long? GatewayFeeAmount { get; private set; }

    public long? NetRevenueAfterGatewayFeeAmount =>
        Status == CoursePurchaseStatus.Paid && GatewayFeeAmount.HasValue
            ? AmountDue - GatewayFeeAmount.Value
            : null;

    /// <summary>Floor-rounded teacher allocation in whole Toman; the platform receives the exact remainder.</summary>
    public long? TeacherRevenueShareAmount =>
        NetRevenueAfterGatewayFeeAmount is long net && TeacherRevenueShareBasisPoints is int share
            ? (long)(((decimal)net * share) / 10_000m)
            : null;

    public long? PlatformRevenueShareAmount =>
        NetRevenueAfterGatewayFeeAmount is long net && TeacherRevenueShareAmount is long teacherShare
            ? net - teacherShare
            : null;

    public bool GrantsCourseEntitlement =>
        Status is CoursePurchaseStatus.Paid or CoursePurchaseStatus.CompletedWithoutPayment;

    public static CoursePurchase Create(
        Guid studentAccountId, Guid courseId, Guid courseVersionId, Guid teacherId,
        string courseTitle, int courseVersionNumber, string currencyCode,
        long listPriceAmount, long discountAmount, int teacherRevenueShareBasisPoints,
        DateTimeOffset createdAt)
    {
        RequireId(studentAccountId, nameof(studentAccountId));
        RequireId(courseId, nameof(courseId));
        RequireId(courseVersionId, nameof(courseVersionId));
        RequireId(teacherId, nameof(teacherId));
        ArgumentException.ThrowIfNullOrWhiteSpace(courseTitle);
        if (courseTitle.Trim().Length > 160)
            throw new ArgumentException("Course title cannot exceed 160 characters.", nameof(courseTitle));
        if (courseVersionNumber <= 0)
            throw new ArgumentOutOfRangeException(nameof(courseVersionNumber));
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);
        var normalizedCurrency = currencyCode.Trim().ToUpperInvariant();
        if (normalizedCurrency.Length != 3 || normalizedCurrency.Any(character => character is < 'A' or > 'Z'))
            throw new ArgumentException("Currency code must be a three-letter ISO-style code.", nameof(currencyCode));
        if (listPriceAmount <= 0)
            throw new ArgumentOutOfRangeException(nameof(listPriceAmount), "List price must be positive.");
        if (discountAmount < 0 || discountAmount > listPriceAmount)
            throw new ArgumentOutOfRangeException(nameof(discountAmount), "Discount must be between zero and the list price.");
        if (teacherRevenueShareBasisPoints is < 0 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(teacherRevenueShareBasisPoints),
                "Teacher revenue share must be between 0 and 10,000 basis points.");

        return new CoursePurchase(Guid.NewGuid(), studentAccountId, courseId, courseVersionId, teacherId,
            courseTitle.Trim(), courseVersionNumber, normalizedCurrency, listPriceAmount, discountAmount,
            teacherRevenueShareBasisPoints, createdAt);
    }

    public void ConfirmVerifiedPayment(
        string paymentProviderCode, string providerTransactionReference, string verifiedCurrencyCode,
        long chargedAmount, long gatewayFeeAmount, DateTimeOffset verifiedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentProviderCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerTransactionReference);
        var provider = paymentProviderCode.Trim().ToLowerInvariant();
        var transactionReference = providerTransactionReference.Trim();
        if (provider.Length > 40)
            throw new ArgumentException("Payment provider code cannot exceed 40 characters.", nameof(paymentProviderCode));
        if (transactionReference.Length > 200)
            throw new ArgumentException("Transaction reference cannot exceed 200 characters.", nameof(providerTransactionReference));
        ArgumentException.ThrowIfNullOrWhiteSpace(verifiedCurrencyCode);
        if (!string.Equals(verifiedCurrencyCode.Trim(), CurrencyCode, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Verified payment currency does not match the purchase currency.");
        if (chargedAmount != AmountDue)
            throw new InvalidOperationException("Verified payment amount does not match the purchase amount.");
        if (gatewayFeeAmount < 0 || gatewayFeeAmount > chargedAmount)
            throw new ArgumentOutOfRangeException(nameof(gatewayFeeAmount));

        if (Status == CoursePurchaseStatus.Paid)
        {
            if (PaymentProviderCode == provider &&
                ProviderTransactionReference == transactionReference &&
                GatewayFeeAmount == gatewayFeeAmount)
                return;
            throw new InvalidOperationException("A different payment has already been confirmed for this purchase.");
        }

        if (Status != CoursePurchaseStatus.PendingPayment)
            throw new InvalidOperationException("Only purchases pending payment can be paid.");

        PaymentProviderCode = provider;
        ProviderTransactionReference = transactionReference;
        GatewayFeeAmount = gatewayFeeAmount;
        CompletedAt = verifiedAt;
        Status = CoursePurchaseStatus.Paid;
    }

    public void CompleteWithoutPayment(DateTimeOffset completedAt)
    {
        if (Status != CoursePurchaseStatus.PendingCompletion || AmountDue != 0)
            throw new InvalidOperationException("Only a fully discounted purchase can be completed without payment.");
        CompletedAt = completedAt;
        Status = CoursePurchaseStatus.CompletedWithoutPayment;
    }

    public void Cancel()
    {
        if (Status is not (CoursePurchaseStatus.PendingPayment or CoursePurchaseStatus.PendingCompletion))
            throw new InvalidOperationException("Only an incomplete purchase can be cancelled.");
        Status = CoursePurchaseStatus.Cancelled;
    }

    private static void RequireId(Guid value, string parameterName)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("Identifier is required.", parameterName);
    }
}
