namespace EduPlatform.Domain.Commerce;

/// <summary>
/// Immutable double-entry allocation of a verified course payment's net proceeds.
/// This subledger allocates net proceeds; gross charge and gateway fee are retained
/// as reconciliation metadata and are not represented as cash-settlement postings.
/// </summary>
public sealed class CourseRevenueLedgerTransaction
{
    private readonly List<CourseRevenueLedgerLine> _lines = [];

    private CourseRevenueLedgerTransaction() { }

    private CourseRevenueLedgerTransaction(
        Guid id, Guid coursePurchaseId, string sourceReference, string currencyCode,
        long grossAmount, long gatewayFeeAmount, long netAmount, DateTimeOffset postedAt)
    {
        Id = id;
        CoursePurchaseId = coursePurchaseId;
        SourceReference = sourceReference;
        CurrencyCode = currencyCode;
        GrossAmount = grossAmount;
        GatewayFeeAmount = gatewayFeeAmount;
        NetAmount = netAmount;
        PostedAt = postedAt;
    }

    public Guid Id { get; private set; }
    public Guid CoursePurchaseId { get; private set; }
    public string SourceReference { get; private set; } = null!;
    public string CurrencyCode { get; private set; } = null!;
    public long GrossAmount { get; private set; }
    public long GatewayFeeAmount { get; private set; }
    public long NetAmount { get; private set; }
    public DateTimeOffset PostedAt { get; private set; }
    public IReadOnlyCollection<CourseRevenueLedgerLine> Lines => _lines.AsReadOnly();

    public static CourseRevenueLedgerTransaction AllocateVerifiedPayment(
        CoursePurchase purchase, DateTimeOffset postedAt)
    {
        ArgumentNullException.ThrowIfNull(purchase);
        if (purchase.Status != CoursePurchaseStatus.Paid || purchase.GatewayFeeAmount is not long fee ||
            purchase.TeacherRevenueShareBasisPoints is not int basisPoints ||
            purchase.TeacherRevenueShareAmount is not long teacherShare ||
            purchase.PlatformRevenueShareAmount is not long platformShare ||
            purchase.NetRevenueAfterGatewayFeeAmount is not long net)
            throw new InvalidOperationException("A paid purchase with a known revenue-share snapshot is required.");

        var gross = purchase.AmountDue;
        if (fee < 0 || fee > gross || net != gross - fee ||
            teacherShare < 0 || platformShare < 0 || teacherShare + platformShare != net ||
            basisPoints is < 0 or > 10_000)
            throw new InvalidOperationException("Purchase revenue allocation is inconsistent.");

        var transaction = new CourseRevenueLedgerTransaction(
            Guid.NewGuid(), purchase.Id, $"course-payment:{purchase.Id:N}",
            purchase.CurrencyCode, gross, fee, net, postedAt);

        transaction._lines.Add(new CourseRevenueLedgerLine(
            transaction.Id, 1, "course-revenue-clearing", LedgerEntryDirection.Debit, net));
        transaction._lines.Add(new CourseRevenueLedgerLine(
            transaction.Id, 2, "teacher-payable", LedgerEntryDirection.Credit, teacherShare));
        transaction._lines.Add(new CourseRevenueLedgerLine(
            transaction.Id, 3, "platform-revenue", LedgerEntryDirection.Credit, platformShare));

        if (transaction._lines.Sum(line => line.Direction == LedgerEntryDirection.Debit ? line.Amount : -line.Amount) != 0)
            throw new InvalidOperationException("Revenue ledger transaction is not balanced.");

        return transaction;
    }
}

public sealed class CourseRevenueLedgerLine
{
    private CourseRevenueLedgerLine() { }

    internal CourseRevenueLedgerLine(
        Guid transactionId, int lineNumber, string accountCode,
        LedgerEntryDirection direction, long amount)
    {
        if (transactionId == Guid.Empty) throw new ArgumentException("Transaction is required.", nameof(transactionId));
        if (lineNumber <= 0) throw new ArgumentOutOfRangeException(nameof(lineNumber));
        ArgumentException.ThrowIfNullOrWhiteSpace(accountCode);
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        TransactionId = transactionId;
        LineNumber = lineNumber;
        AccountCode = accountCode;
        Direction = direction;
        Amount = amount;
    }

    public Guid TransactionId { get; private set; }
    public int LineNumber { get; private set; }
    public string AccountCode { get; private set; } = null!;
    public LedgerEntryDirection Direction { get; private set; }
    public long Amount { get; private set; }
}

public enum LedgerEntryDirection
{
    Debit = 1,
    Credit = 2
}
