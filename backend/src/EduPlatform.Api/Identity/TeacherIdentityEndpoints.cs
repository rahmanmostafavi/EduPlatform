using EduPlatform.Api.Auth;
using EduPlatform.Application.Identity;

namespace EduPlatform.Api.Identity;

public static class TeacherIdentityEndpoints
{
    public static IEndpointRouteBuilder MapTeacherIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/teacher-auth").WithTags("Teacher Identity");

        group.MapPost("/sign-in/request-code", async Task<IResult> (
            TeacherSignInRequestCode request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            // Keep teacher OTP storage and delivery independent from student OTP.
            if (services.GetService<IOneTimePasswordDelivery>() is null)
                return Results.Problem(title: "Teacher identity delivery is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            try
            {
                await services.GetRequiredService<TeacherSignInService>()
                    .RequestCodeAsync(request.PhoneNumberE164, cancellationToken);
            }
            catch (OtpRequestThrottledException)
            {
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            return Results.Accepted(value: new { message = "If the teacher account is eligible, a code has been sent." });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.TeacherOtpPhone("teacher.sign-in.request-code")));

        group.MapPost("/sign-in/verify-code", async Task<IResult> (
            TeacherSignInVerifyCode request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IOneTimePasswordDelivery>() is null ||
                services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Teacher identity or access-token signing is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<TeacherSignInService>()
                .SignInAsync(request.PhoneNumberE164, request.Code, request.DeviceLabel, cancellationToken);
            if (session is null) return Results.Unauthorized();

            var accessToken = services.GetRequiredService<AccessTokenIssuer>()
                .IssueTeacher(session.TeacherAccountId, session.SessionId);
            return Results.Ok(new
            {
                session.SessionId,
                session.TeacherAccountId,
                session.RefreshToken,
                refreshTokenExpiresAt = session.ExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt
            });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.TeacherPhone("teacher.sign-in.verify-code")));

        group.MapPost("/session/refresh", async Task<IResult> (
            TeacherRefreshSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Access-token signing is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            RotatedTeacherSession? rotated;
            try
            {
                rotated = await services.GetRequiredService<TeacherSessionService>()
                    .RotateAsync(request.RefreshToken, cancellationToken);
            }
            catch (Exception exception) when (SqlServerDeadlockDetector.IsDeadlock(exception))
            {
                // The competing request may have committed the one-time token rotation.
                // Never advise retrying the old refresh token after this conflict.
                return SqlServerDeadlockResponse.ForTeacher();
            }
            if (rotated is null) return Results.Unauthorized();

            var accessToken = services.GetRequiredService<AccessTokenIssuer>()
                .IssueTeacher(rotated.TeacherAccountId, rotated.SessionId);
            return Results.Ok(new
            {
                rotated.SessionId,
                rotated.TeacherAccountId,
                rotated.RefreshToken,
                refreshTokenExpiresAt = rotated.ExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt
            });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.RefreshCredential("teacher.session.refresh")));

        group.MapPost("/session/logout", async Task<IResult> (
            TeacherLogoutSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<ITeacherSessionRepository>() is null)
                return Results.Problem(title: "Teacher identity is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var revoked = await services.GetRequiredService<TeacherSessionService>()
                .RevokeByRefreshTokenAsync(request.RefreshToken, cancellationToken);
            return revoked ? Results.NoContent() : Results.Unauthorized();
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.RefreshCredential("teacher.session.logout")));

        group.MapPut("/profile", async Task<IResult> (
            UpdateTeacherProfileRequest request,
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            var subject = httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.User.FindFirst("sub")?.Value;
            if (!Guid.TryParse(subject, out var teacherId) || teacherId == Guid.Empty)
                return Results.Forbid();

            try
            {
                var profile = await services.GetRequiredService<UpdateTeacherProfileService>()
                    .UpdateAsync(teacherId, request.DisplayName, request.Bio, request.AvatarReference,
                        request.IsPubliclyVisible, cancellationToken);
                return profile is null ? Results.NotFound() : Results.Ok(profile);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { message = exception.Message });
            }
            catch (InvalidOperationException exception)
            {
                return Results.BadRequest(new { message = exception.Message });
            }
        }).RequireAuthorization(policy => policy.RequireRole("Teacher"));

        return endpoints;
    }

    public sealed record TeacherSignInRequestCode(string PhoneNumberE164);
    public sealed record TeacherSignInVerifyCode(string PhoneNumberE164, string Code, string? DeviceLabel);
    public sealed record TeacherRefreshSessionRequest(string RefreshToken);
    public sealed record TeacherLogoutSessionRequest(string RefreshToken);
    public sealed record UpdateTeacherProfileRequest(string DisplayName, string? Bio, string? AvatarReference, bool IsPubliclyVisible);
}
