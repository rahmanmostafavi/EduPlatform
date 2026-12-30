using System.Security.Claims;
using EduPlatform.Application.Commerce;
using EduPlatform.Api.Auth;

namespace EduPlatform.Api.Media;

public static class OfflineMediaLicenseEndpoints
{
    public static IEndpointRouteBuilder MapOfflineMediaLicenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/media/offline-licenses")
            .WithTags("Offline media licenses")
            .RequireAuthorization(policy => policy.RequireClaim("account_type", "student"));

        group.MapPost("/", async Task<IResult> (
            IssueOfflineLicenseRequest request,
            HttpContext context,
            IssueOfflineMediaLicenseService service,
            CancellationToken cancellationToken) =>
        {
            var subject = context.User.FindFirstValue("sub") ??
                context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(subject, out var studentId) || studentId == Guid.Empty)
                return Results.Unauthorized();

            if (request.EntitlementId == Guid.Empty ||
                string.IsNullOrWhiteSpace(request.DeviceId) ||
                request.DeviceId.Length > 128)
                return Results.BadRequest(new { message = "A valid entitlement and device identifier are required." });

            try
            {
                var grant = await service.IssueOrRenewAsync(
                    studentId, request.EntitlementId, request.DeviceId, cancellationToken);
                return grant is null
                    ? Results.Conflict(new { message = "The account, course entitlement, or active-device limit does not allow this license." })
                    : Results.Ok(grant);
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { message = "Invalid offline license request." });
            }
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.offline-license.issue")));

        return endpoints;
    }

    public sealed record IssueOfflineLicenseRequest(Guid EntitlementId, string DeviceId);
}
