namespace EduPlatform.Domain.Commerce;

/// <summary>Durable access grant for one student and one purchased course version.</summary>
public sealed class CourseEntitlement
{
    private CourseEntitlement() { }

    private CourseEntitlement(Guid id, Guid coursePurchaseId, Guid studentAccountId,
        Guid courseId, Guid courseVersionId, DateTimeOffset grantedAt)
    {
        Id = id;
        CoursePurchaseId = coursePurchaseId;
        StudentAccountId = studentAccountId;
        CourseId = courseId;
        CourseVersionId = courseVersionId;
        GrantedAt = grantedAt;
    }

    public Guid Id { get; private set; }
    public Guid CoursePurchaseId { get; private set; }
    public Guid StudentAccountId { get; private set; }
    public Guid CourseId { get; private set; }
    public Guid CourseVersionId { get; private set; }
    public DateTimeOffset GrantedAt { get; private set; }

    public static CourseEntitlement Grant(CoursePurchase purchase, DateTimeOffset grantedAt)
    {
        ArgumentNullException.ThrowIfNull(purchase);
        if (!purchase.GrantsCourseEntitlement)
            throw new InvalidOperationException("An entitlement can only be granted from a completed purchase.");

        return new CourseEntitlement(Guid.NewGuid(), purchase.Id, purchase.StudentAccountId,
            purchase.CourseId, purchase.CourseVersionId, grantedAt);
    }
}
