using System.Security.Claims;
using EduPlatform.Api.Auth;
using EduPlatform.Api.Identity;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Api.Commerce;

/// <summary>Administrator-only management of the server-authoritative course price and teacher share.</summary>
public static class AdminCourseOfferEndpoints
{
    public static IEndpointRouteBuilder MapAdminCourseOfferEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/courses")
            .WithTags("Administrator Course Commerce")
            .RequireAuthorization()
            .RequireAdminPermission("admin.commerce.manage")
            .AddEndpointFilter(new DistributedIdentityRateLimitFilter(
                IdentityRateLimitDescriptors.AdminSubject("commerce.offer.update")));

        group.MapPut("/{courseId:guid}/offer", async Task<IResult> (
            Guid courseId,
            UpdateCourseOfferRequest request,
            ClaimsPrincipal user,
            [FromServices] EduPlatformDbContext db,
            [FromServices] TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            if (request is null || courseId == Guid.Empty)
                return Results.BadRequest(new { error = "A valid course identifier is required." });

            if (request.ListPriceToman <= 0 || request.DiscountToman < 0 ||
                request.DiscountToman > request.ListPriceToman ||
                request.TeacherRevenueShareBasisPoints is < 0 or > 10_000)
                return Results.BadRequest(new
                {
                    error = "Price must be positive; discount must be between zero and price; teacher share must be 0..10000 basis points."
                });

            if (!TryGetAdminIdentity(user, out var adminId, out var sessionId))
                return Results.Forbid();

            var course = await db.Courses.SingleOrDefaultAsync(x => x.Id == courseId, cancellationToken);
            if (course is null || course.IsArchived)
                return Results.NotFound();

            if (course.CurrentPublishedVersionId is not Guid publishedVersionId)
                return Results.Conflict(new { error = "The course has no published version to sell." });

            var versionIsPublished = await db.CourseVersions
                .AnyAsync(x => x.Id == publishedVersionId && x.Status == CourseVersionStatus.Published, cancellationToken);
            if (!versionIsPublished)
                return Results.Conflict(new { error = "The current course version is not published." });

            var now = clock.GetUtcNow();
            var offer = await db.CourseOffers.SingleOrDefaultAsync(x => x.CourseId == courseId, cancellationToken);
            var created = offer is null;
            if (offer is null)
            {
                offer = CourseOffer.Create(courseId, publishedVersionId,
                    request.ListPriceToman, request.DiscountToman,
                    request.TeacherRevenueShareBasisPoints, now, request.IsAvailable);
                db.CourseOffers.Add(offer);
            }
            else
            {
                offer.UpdateTerms(publishedVersionId, request.ListPriceToman,
                    request.DiscountToman, request.TeacherRevenueShareBasisPoints,
                    request.IsAvailable, now);
            }

            db.SecurityAuditEvents.Add(SecurityAuditEvent.CreateAdminCourseOfferMutation(
                now, adminId, sessionId, courseId, created));

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict(new { error = "The course offer changed concurrently. Reload the current terms before retrying." });
            }
            catch (DbUpdateException exception) when (exception.GetBaseException() is SqlException { Number: 2601 or 2627 })
            {
                return Results.Conflict(new { error = "A course offer was created concurrently. Reload the current terms before retrying." });
            }

            return Results.Ok(new
            {
                courseId,
                courseVersionId = publishedVersionId,
                currency = "IRR",
                amountUnit = "Toman",
                request.ListPriceToman,
                request.DiscountToman,
                payableToman = request.ListPriceToman - request.DiscountToman,
                request.TeacherRevenueShareBasisPoints,
                request.IsAvailable,
                updatedAt = now
            });
        });

        return endpoints;
    }

    private static bool TryGetAdminIdentity(ClaimsPrincipal user, out Guid adminId, out Guid sessionId)
    {
        adminId = Guid.Empty;
        sessionId = Guid.Empty;
        return string.Equals(user.FindFirstValue("account_type"), "admin", StringComparison.Ordinal) &&
               Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out adminId) &&
               Guid.TryParse(user.FindFirstValue("sid"), out sessionId);
    }

    public sealed record UpdateCourseOfferRequest(
        long ListPriceToman,
        long DiscountToman,
        int TeacherRevenueShareBasisPoints,
        bool IsAvailable);
}
