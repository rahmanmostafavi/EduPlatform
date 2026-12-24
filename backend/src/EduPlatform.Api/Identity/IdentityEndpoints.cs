using EduPlatform.Application.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace EduPlatform.Api.Identity;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/identity").WithTags("Identity");

        group.MapPost("/register", async Task<IResult> (
            RegisterStudentRequest request,
            IServiceProvider services,
            ILogger<IdentityEndpoints> logger,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IStudentAccountRepository>() is null ||
                services.GetService<IOneTimePasswordDelivery>() is null)
            {
                return Results.Problem(
                    title: "Identity service is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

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
        }).RequireRateLimiting("identity-otp");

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
        }).RequireRateLimiting("identity-otp");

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
        }).RequireRateLimiting("identity-otp");

        group.MapPost("/sign-in/verify-code", async Task<IResult> (
            SignInVerifyCode request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<IOneTimePasswordDelivery>() is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<StudentSignInService>()
                .SignInAsync(request.PhoneNumberE164, request.Code, request.DeviceLabel, cancellationToken);

            return session is null
                ? Results.Unauthorized()
                : Results.Ok(new { session.SessionId, session.RefreshToken, session.ExpiresAt });
        }).RequireRateLimiting("identity-otp");

        group.MapPost("/session/refresh", async Task<IResult> (
            RefreshSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            var rotated = await services.GetRequiredService<StudentSessionService>()
                .RotateAsync(request.RefreshToken, cancellationToken);
            return rotated is null
                ? Results.Unauthorized()
                : Results.Ok(new { rotated.SessionId, rotated.StudentAccountId, rotated.RefreshToken, rotated.ExpiresAt });
        }).RequireRateLimiting("identity-otp");

        group.MapPost("/session/logout", async Task<IResult> (
            LogoutSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            var revoked = await services.GetRequiredService<StudentSessionService>()
                .RevokeByRefreshTokenAsync(request.RefreshToken, cancellationToken);
            return revoked ? Results.NoContent() : Results.Unauthorized();
        }).RequireRateLimiting("identity-otp");

        return endpoints;
    }

    public sealed record RegisterStudentRequest(string PhoneNumberE164);
    public sealed record VerifyStudentPhoneRequest(string PhoneNumberE164, string Code);
    public sealed record SignInRequestCode(string PhoneNumberE164);
    public sealed record SignInVerifyCode(string PhoneNumberE164, string Code, string? DeviceLabel);
    public sealed record RefreshSessionRequest(string RefreshToken);
    public sealed record LogoutSessionRequest(string RefreshToken);
}
