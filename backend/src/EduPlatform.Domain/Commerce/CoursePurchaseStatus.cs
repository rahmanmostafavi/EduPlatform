namespace EduPlatform.Domain.Commerce;

public enum CoursePurchaseStatus
{
    PendingPayment = 1,
    PendingCompletion = 2,
    Paid = 3,
    CompletedWithoutPayment = 4,
    Cancelled = 5
}
