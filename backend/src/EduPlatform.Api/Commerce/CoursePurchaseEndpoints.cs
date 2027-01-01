using System.Security.Claims;
using EduPlatform.Application.Commerce;
using EduPlatform.Api.Identity;
using EduPlatform.Domain.Commerce;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Api.Commerce;

/// <summary>Creates a student purchase using only the server-owned current course offer.</summary>
public static class CoursePurchaseEndpoints
{
    public static IEndpointRouteBuilder MapCoursePurchaseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/purchases", async Task<IResult> (
            CreateCoursePurchaseRequest request,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (request is null || request.CourseId == Guid.Empty)
                return Results.BadRequest(new { error = "A valid course identifier is required." });

            var principal = httpContext.User;
            if (principal.Identity?.IsAuthenticated != true ||
                !string.Equals(principal.FindFirstValue("account_type"), "student", StringComparison.Ordinal) ||
                !Guid.TryParse(principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier), out var studentId) ||
                studentId == Guid.Empty ||
                !Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId) ||
                sessionId == Guid.Empty)
                return Results.Unauthorized();

            // The JWT validation pipeline checks this server-side session and account
            // before this handler is reached. Never accept an account ID from the body.
            var service = httpContext.RequestServices.GetService<CreateCoursePurchaseService>();
            if (service is null)
                return Results.Problem(
                    title: "Course purchasing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            try
            {
                var purchase = await service.CreateAsync(studentId, request.CourseId, cancellationToken);
                return Results.Created($"/api/v1/purchases/{purchase.Id}", new
                {
                    purchaseId = purchase.Id,
                    courseId = purchase.CourseId,
                    courseVersionId = purchase.CourseVersionId,
                    purchase.CourseTitle,
                    purchase.CourseVersionNumber,
                    currency = purchase.CurrencyCode,
                    amountUnit = "Toman",
                    purchase.ListPriceAmount,
                    purchase.DiscountAmount,
                    purchase.AmountDue,
                    status = purchase.Status.ToString(),
                    entitlementGranted = purchase.GrantsCourseEntitlement,
                    purchase.CreatedAt
                });
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound(new { error = "The course is not published or has no current offer." });
            }
            catch (InvalidOperationException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (DbUpdateException exception) when (exception.GetBaseException() is SqlException { Number: 2601 or 2627 })
            {
                // The filtered unique purchase/entitlement indexes arbitrate concurrent
                // requests. A duplicate race is a conflict, not a second entitlement.
                return Results.Conflict(new { error = "A purchase or entitlement for this course version already exists." });
            }
        })
        .WithTags("Course Purchases")
        .RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim("account_type", "student"))
        .AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("commerce.purchase.create")));

        return endpoints;
    }

    public sealed record CreateCoursePurchaseRequest(Guid CourseId);
}
