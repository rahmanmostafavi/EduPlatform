using System.Security.Cryptography;
using System.Text;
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
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (authenticatedStudentAccountId == Guid.Empty)
            throw new ArgumentException("An authenticated student account is required.", nameof(authenticatedStudentAccountId));
        if (courseId == Guid.Empty)
            throw new ArgumentException("A course is required.", nameof(courseId));
        if (!IsValidIdempotencyKey(idempotencyKey))
            throw new ArgumentException("A cryptographically random Idempotency-Key header of 43 to 128 base64url characters is required.", nameof(idempotencyKey));

        var keyHash = SHA256.HashData(Encoding.ASCII.GetBytes(idempotencyKey!));
        var canonicalRequest = $"checkout:v1\n{authenticatedStudentAccountId:N}\n{courseId:N}";
        var requestFingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest));
        var now = timeProvider.GetUtcNow();

        // Resolve a valid retry before looking up today's offer: replay must return the
        // original purchase even if the offer has since changed or become unavailable.
        var original = await purchases.GetExistingIdempotentAsync(
            authenticatedStudentAccountId, courseId, keyHash, requestFingerprint, now, cancellationToken);
        if (original is not null)
            return original;

        var offer = await offers.GetCurrentOfferAsync(courseId, cancellationToken)
            ?? throw new KeyNotFoundException("A purchasable published course was not found.");

        if (!offer.IsAvailable)
            throw new InvalidOperationException("This course is not currently available for purchase.");
        if (offer.CourseId != courseId)
            throw new InvalidOperationException("The resolved offer does not match the requested course.");

        var purchase = CoursePurchase.Create(
            authenticatedStudentAccountId, offer.CourseId, offer.CourseVersionId, offer.TeacherId,
            offer.CourseTitle, offer.CourseVersionNumber, offer.CurrencyCode,
            offer.ListPriceAmount, offer.DiscountAmount, offer.TeacherRevenueShareBasisPoints, now);

        if (purchase.Status == CoursePurchaseStatus.PendingCompletion)
            purchase.CompleteWithoutPayment(now);

        return await purchases.CreateIdempotentlyAsync(
            purchase, keyHash, requestFingerprint, now, cancellationToken);
    }

    private static bool IsValidIdempotencyKey(string? key) =>
        key is { Length: >= 43 and <= 128 } &&
        key.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
}
