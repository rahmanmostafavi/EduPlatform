using EduPlatform.Application.Identity;
using EduPlatform.Api.Auth;
using Microsoft.Data.SqlClient;

namespace EduPlatform.Api.Identity;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/identity").WithTags("Identity");

        group.MapPost("/register", async Task<IResult> (
            RegisterStudentRequest request,
            IServiceProvider services,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IStudentAccountRepository>() is null ||
                services.GetService<IOneTimePasswordDelivery>() is null)
            {
                return Results.Problem(
                    title: "Identity service is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var logger = loggerFactory.CreateLogger("EduPlatform.Api.Identity.IdentityEndpoints");
            var service = services.GetRequiredService<RegisterStudentAccountService>();
            try
            {
                var result = await service.RegisterAsync(request.PhoneNumberE164, cancellationToken);
                return Results.Accepted(value: new { result.AccountId, status = result.Status.ToString() });
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { message = "Enter a valid Iranian mobile number." });
            }
            catch (DuplicateStudentPhoneException)
            {
                return Results.Conflict(new { message = "Registration cannot be completed for this phone number." });
            }
            catch (OtpRequestThrottledException)
            {
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Student registration request failed.");
                return Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
                    title: "Registration could not be completed.");
            }
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentPhone("student.register")));

        group.MapPost("/verify-phone", async Task<IResult> (
            VerifyStudentPhoneRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IStudentAccountRepository>() is null ||
                services.GetService<IOneTimePasswordDelivery>() is null)
            {
                return Results.Problem(
                    title: "Identity service is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var service = services.GetRequiredService<VerifyStudentPhoneService>();
            var verified = await service.VerifyAsync(
                request.PhoneNumberE164,
                request.Code,
                cancellationToken);

            if (verified)
            {
                return Results.Ok(new { verified = true, status = "Active" });
            }

            return Results.BadRequest(new { verified = false, message = "The verification code or account is invalid." });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentPhone("student.phone.verify")));

        group.MapPost("/sign-in/request-code", async Task<IResult> (
            SignInRequestCode request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IOneTimePasswordDelivery>() is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            try
            {
                await services.GetRequiredService<StudentSignInService>()
                    .RequestCodeAsync(request.PhoneNumberE164, cancellationToken);
            }
            catch (OtpRequestThrottledException)
            {
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            return Results.Accepted(value: new { message = "If the account is eligible, a code has been sent." });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentPhone("student.sign-in.request-code")));

        group.MapPost("/sign-in/verify-code", async Task<IResult> (
            SignInVerifyCode request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IOneTimePasswordDelivery>() is null ||
                services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Identity service or access-token signing is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<StudentSignInService>()
                .SignInAsync(request.PhoneNumberE164, request.Code, request.DeviceLabel, cancellationToken);

            if (session is null)
                return Results.Unauthorized();

            var accessToken = services.GetRequiredService<AccessTokenIssuer>()
                .Issue(session.AccountId, session.SessionId);
            return Results.Ok(new
            {
                session.SessionId,
                session.RefreshToken,
                refreshTokenExpiresAt = session.ExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt
            });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentPhone("student.sign-in.verify-code")));

        group.MapPost("/session/refresh", async Task<IResult> (
            RefreshSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Access-token signing is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            RotatedStudentSession? rotated;
            try
            {
                rotated = await services.GetRequiredService<StudentSessionService>()
                    .RotateAsync(request.RefreshToken, cancellationToken);
            }
            catch (Exception exception) when (IsSqlServerDeadlock(exception))
            {
                // A concurrent refresh may have committed while this transaction was
                // selected as the deadlock victim. Retrying the old token can trigger
                // reuse detection and revoke the family; serialize refreshes client-side.
                return Results.Conflict(new
                {
                    error = "The student session was refreshed concurrently. Use the credentials returned by the successful request, or sign in again."
                });
            }

            if (rotated is null)
                return Results.Unauthorized();

            var accessToken = services.GetRequiredService<AccessTokenIssuer>()
                .Issue(rotated.StudentAccountId, rotated.SessionId);
            return Results.Ok(new
            {
                rotated.SessionId,
                rotated.StudentAccountId,
                rotated.RefreshToken,
                refreshTokenExpiresAt = rotated.ExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt
            });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.RefreshCredential("student.session.refresh")));

        group.MapPost("/session/logout", async Task<IResult> (
            LogoutSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IStudentSessionRepository>() is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var revoked = await services.GetRequiredService<StudentSessionService>()
                .RevokeByRefreshTokenAsync(request.RefreshToken, cancellationToken);
            return revoked ? Results.NoContent() : Results.Unauthorized();
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.RefreshCredential("student.session.logout")));

        return endpoints;
    }

    private static bool IsSqlServerDeadlock(Exception exception) =>
        exception is SqlException { Number: 1205 } ||
        exception.GetBaseException() is SqlException { Number: 1205 };

    public sealed record RegisterStudentRequest(string PhoneNumberE164);
    public sealed record VerifyStudentPhoneRequest(string PhoneNumberE164, string Code);
    public sealed record SignInRequestCode(string PhoneNumberE164);
    public sealed record SignInVerifyCode(string PhoneNumberE164, string Code, string? DeviceLabel);
    public sealed record RefreshSessionRequest(string RefreshToken);
    public sealed record LogoutSessionRequest(string RefreshToken);
}
