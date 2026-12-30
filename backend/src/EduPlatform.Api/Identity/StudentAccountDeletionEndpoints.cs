using System.Security.Claims;
using EduPlatform.Application.Identity;
using EduPlatform.Api.Auth;

namespace EduPlatform.Api.Identity;

public static class StudentAccountDeletionEndpoints
{
    public static IEndpointRouteBuilder MapStudentAccountDeletionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/identity/account/deletion")
            .WithTags("Identity").RequireAuthorization(policy => policy.RequireClaim("account_type", "student"));
        group.MapPost("/request-code", async Task<IResult> (HttpContext context, IServiceProvider services, CancellationToken token) =>
        {
            if (!TryAccountId(context.User, out var accountId)) return Results.Unauthorized();
            var service = services.GetService<StudentAccountDeletionService>();
            if (service is null) return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
            try
            {
                var sent = await service.RequestCodeAsync(accountId, token);
                return sent ? Results.Accepted(value: new { message = "If the account is eligible, a deletion confirmation code has been sent." })
                    : Results.Conflict(new { message = "Account deletion cannot be started." });
            }
            catch (OtpRequestThrottledException) { return Results.StatusCode(StatusCodes.Status429TooManyRequests); }
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentSubject("student.account-deletion.request-code")));
        group.MapPost("/confirm", async Task<IResult> (ConfirmRequest request, HttpContext context, IServiceProvider services, CancellationToken token) =>
        {
            if (!TryAccountId(context.User, out var accountId)) return Results.Unauthorized();
            var service = services.GetService<StudentAccountDeletionService>();
            if (service is null) return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
            var deleted = await service.ConfirmAsync(accountId, request.Code, token);
            return deleted ? Results.NoContent() : Results.BadRequest(new { message = "The confirmation code is invalid or the account cannot be deleted." });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentSubject("student.account-deletion.confirm")));
        return endpoints;
    }
    private static bool TryAccountId(ClaimsPrincipal principal, out Guid accountId)
    {
        var value = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out accountId) && accountId != Guid.Empty;
    }
    public sealed record ConfirmRequest(string Code);
}
