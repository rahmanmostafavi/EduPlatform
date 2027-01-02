using System.Security.Claims;
using EduPlatform.Application.Commerce;
using EduPlatform.Api.Auth;
using EduPlatform.Api.Identity;

namespace EduPlatform.Api.Media;

public static class OfflineMediaLicenseEndpoints
{
    public static IEndpointRouteBuilder MapOfflineMediaLicenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/media/offline-licenses")
            .WithTags("Offline media licenses")
            .RequireAuthorization(policy => policy.RequireClaim("account_type", "student"));

        group.MapPost("/", async Task<IResult> (IssueOfflineLicenseRequest request,
            HttpContext context, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            var service = services.GetService<IssueOfflineMediaLicenseService>();
            if (service is null)
                return Results.Problem(title: "Offline media licensing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var subject = context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(subject, out var studentId) || studentId == Guid.Empty) return Results.Unauthorized();

            try
            {
                var grant = await service.IssueOrRenewAsync(studentId, request.EntitlementId,
                    request.DevicePublicKey, request.Nonce, request.TimestampUnixMs,
                    request.Signature, cancellationToken);
                return grant is null
                    ? Results.Conflict(new { message = "Account, entitlement, replay protection, or two-device policy rejected this request." })
                    : Results.Ok(grant);
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { message = "Invalid or expired device proof." });
            }
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.offline-license.issue")));

        return endpoints;
    }

    public sealed record IssueOfflineLicenseRequest(Guid EntitlementId, string DevicePublicKey,
        string Nonce, long TimestampUnixMs, string Signature);
}
