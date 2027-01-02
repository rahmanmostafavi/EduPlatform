using System.Security.Claims;
using EduPlatform.Application.Commerce;
using EduPlatform.Api.Identity;
using EduPlatform.Domain.Commerce;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Api.Commerce;

/// <summary>Student purchase creation and private purchase history.</summary>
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

            if (!TryGetStudentIdentity(httpContext.User, out var studentId))
                return Results.Unauthorized();

            var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var service = httpContext.RequestServices.GetService<CreateCoursePurchaseService>();
            if (service is null)
                return Results.Problem(
                    title: "Course purchasing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            try
            {
                var purchase = await service.CreateAsync(
                    studentId, request.CourseId, idempotencyKey, cancellationToken);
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
            catch (ArgumentException)
            {
                return Results.BadRequest(new { code = "invalid_idempotency_key", error = "A valid Idempotency-Key header is required." });
            }
            catch (InvalidOperationException exception) when (
                exception.Message is "checkout_idempotency_key_expired" or
                "checkout_idempotency_key_conflict" or
                "A purchase or entitlement for this course version already exists.")
            {
                return Results.Conflict(new { code = exception.Message, error = "The checkout request conflicts with an existing or expired request." });
            }
            catch (DbUpdateException exception) when (exception.GetBaseException() is SqlException { Number: 2601 or 2627 })
            {
                return Results.Conflict(new { code = "purchase_conflict", error = "A purchase or entitlement for this course version already exists." });
            }
        })
        .WithTags("Course Purchases")
        .RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim("account_type", "student"))
        .AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("commerce.purchase.create")));

        endpoints.MapGet("/api/v1/purchases", async Task<IResult> (
            int? page,
            int? pageSize,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentIdentity(httpContext.User, out var studentId))
                return Results.Unauthorized();

            var pageNumber = page ?? 1;
            var size = pageSize ?? 20;
            if (pageNumber < 1 || size is < 1 or > 50 || (long)(pageNumber - 1) * size > int.MaxValue)
                return Results.BadRequest(new { error = "Page must be positive, pageSize must be between 1 and 50, and the requested offset must be supported." });

            var db = httpContext.RequestServices.GetService<EduPlatformDbContext>();
            if (db is null)
                return Results.Problem(
                    title: "Purchase history is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var purchases = db.CoursePurchases.AsNoTracking()
                .Where(item => item.StudentAccountId == studentId);
            var totalCount = await purchases.CountAsync(cancellationToken);
            var items = await purchases
                .OrderByDescending(item => item.CreatedAt)
                .ThenByDescending(item => item.Id)
                .Skip((pageNumber - 1) * size)
                .Take(size)
                .Select(item => new
                {
                    purchaseId = item.Id,
                    courseId = item.CourseId,
                    courseVersionId = item.CourseVersionId,
                    item.CourseTitle,
                    item.CourseVersionNumber,
                    currency = item.CurrencyCode,
                    amountUnit = "Toman",
                    item.ListPriceAmount,
                    item.DiscountAmount,
                    item.AmountDue,
                    status = item.Status.ToString(),
                    entitlementGranted = item.Status == CoursePurchaseStatus.Paid ||
                        item.Status == CoursePurchaseStatus.CompletedWithoutPayment,
                    item.CreatedAt,
                    item.CompletedAt
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(new { page = pageNumber, pageSize = size, totalCount, items });
        })
        .WithTags("Course Purchases")
        .RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim("account_type", "student"))
        .AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("commerce.purchase.history")));

        endpoints.MapGet("/api/v1/purchases/{purchaseId:guid}", async Task<IResult> (
            Guid purchaseId,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentIdentity(httpContext.User, out var studentId))
                return Results.Unauthorized();
            if (purchaseId == Guid.Empty)
                return Results.NotFound();

            var db = httpContext.RequestServices.GetService<EduPlatformDbContext>();
            if (db is null)
                return Results.Problem(
                    title: "Purchase details are not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var purchase = await db.CoursePurchases.AsNoTracking()
                .Where(item => item.Id == purchaseId && item.StudentAccountId == studentId)
                .Select(item => new
                {
                    purchaseId = item.Id,
                    courseId = item.CourseId,
                    courseVersionId = item.CourseVersionId,
                    item.CourseTitle,
                    item.CourseVersionNumber,
                    currency = item.CurrencyCode,
                    amountUnit = "Toman",
                    item.ListPriceAmount,
                    item.DiscountAmount,
                    item.AmountDue,
                    status = item.Status.ToString(),
                    entitlementGranted = item.Status == CoursePurchaseStatus.Paid ||
                        item.Status == CoursePurchaseStatus.CompletedWithoutPayment,
                    item.CreatedAt,
                    item.CompletedAt,
                    item.PaymentProviderCode,
                    item.ProviderTransactionReference
                })
                .SingleOrDefaultAsync(cancellationToken);

            return purchase is null ? Results.NotFound() : Results.Ok(purchase);
        })
        .WithTags("Course Purchases")
        .RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim("account_type", "student"))
        .AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("commerce.purchase.details")));

        return endpoints;
    }

    private static bool TryGetStudentIdentity(ClaimsPrincipal principal, out Guid studentId)
    {
        studentId = Guid.Empty;
        return principal.Identity?.IsAuthenticated == true &&
            string.Equals(principal.FindFirstValue("account_type"), "student", StringComparison.Ordinal) &&
            Guid.TryParse(principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier), out studentId) &&
            studentId != Guid.Empty &&
            Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId) &&
            sessionId != Guid.Empty;
    }

    public sealed record CreateCoursePurchaseRequest(Guid CourseId);
}
