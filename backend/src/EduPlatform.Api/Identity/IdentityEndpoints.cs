using System.Security.Claims;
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
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentOtpPhone("student.register")));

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
            var verified = await service.VerifyAsync(request.PhoneNumberE164, request.Code, cancellationToken);
            if (verified)
                return Results.Ok(new { verified = true, status = "Active" });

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
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptors.StudentOtpPhone("student.sign-in.request-code")));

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
                studentAccountId = session.AccountId,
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
            if (request.RefreshRequestId == Guid.Empty)
                return Results.BadRequest(new { error = "A valid refreshRequestId is required." });
            if (services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Access-token signing is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            RotatedStudentSession? rotated;
            try
            {
                rotated = await services.GetRequiredService<StudentSessionService>()
                    .RotateAsync(request.RefreshToken, request.RefreshRequestId, cancellationToken);
            }
            catch (Exception exception) when (IsSqlServerDeadlock(exception))
            {
                return Results.Conflict(new { error = "Retry this refresh using the same refreshRequestId." });
            }

            if (rotated is null) return Results.Unauthorized();
            var accessToken = services.GetRequiredService<AccessTokenIssuer>()
                .Issue(rotated.StudentAccountId, rotated.SessionId);
            return Results.Ok(new
            {
                rotated.SessionId, rotated.StudentAccountId, rotated.RefreshToken,
                refreshTokenExpiresAt = rotated.ExpiresAt,
                accessToken = accessToken.Token, accessTokenExpiresAt = accessToken.ExpiresAt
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

        var studentSessions = group.MapGroup("/session")
            .RequireAuthorization(policy => policy.RequireClaim("account_type", "student"));

        studentSessions.MapGet("/active", async Task<IResult> (
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentAccountId(httpContext.User, out var accountId) ||
                !Guid.TryParse(httpContext.User.FindFirstValue("sid"), out var currentSessionId))
                return Results.Unauthorized();

            var active = await services.GetRequiredService<StudentSessionService>()
                .ListActiveSessionsAsync(accountId, currentSessionId, cancellationToken);
            return Results.Ok(new { sessions = active });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.session.list-active")));

        studentSessions.MapPost("/logout-all", async Task<IResult> (
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentAccountId(httpContext.User, out var accountId))
                return Results.Unauthorized();

            var revokedCount = await services.GetRequiredService<StudentSessionService>()
                .RevokeAllSessionsAsync(accountId, cancellationToken);
            return Results.Ok(new { revokedSessions = revokedCount });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.session.logout-all")));

        var phoneChange = group.MapGroup("/phone/change")
            .RequireAuthorization(policy => policy.RequireClaim("account_type", "student"));

        phoneChange.MapPost("/request-code", async Task<IResult> (
            ChangeStudentPhoneRequestCode request,
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentAccountId(httpContext.User, out var accountId) ||
                !Guid.TryParse(httpContext.User.FindFirstValue("sid"), out var sessionId) ||
                sessionId == Guid.Empty)
                return Results.Unauthorized();

            var service = services.GetService<ChangeStudentPhoneNumberService>();
            if (service is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            try
            {
                var requestId = await service.RequestAsync(
                    accountId, sessionId, request.DeviceLabel, request.NewPhoneNumberE164, cancellationToken);
                return requestId is { } id
                    ? Results.Accepted(value: new { requestId = id, expiresInSeconds = 600 })
                    : Results.Conflict(new { message = "The account, active session, or requested phone number is unavailable, or another request is pending." });
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { message = "Enter a valid Iranian mobile number different from the current number." });
            }
            catch (OtpRequestThrottledException)
            {
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentPhoneChangeOtp("student.phone-change.request-code")));

        phoneChange.MapGet("/pending", async Task<IResult> (
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentAccountId(httpContext.User, out var accountId))
                return Results.Unauthorized();

            var service = services.GetService<ChangeStudentPhoneNumberService>();
            if (service is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var pending = await service.GetLatestPendingAsync(accountId, cancellationToken);
            return pending is null
                ? Results.NoContent()
                : Results.Ok(new
                {
                    pending.Id,
                    newPhoneNumberE164 = MaskPhoneNumber(pending.NewPhoneNumberE164),
                    deviceLabel = pending.DeviceLabel,
                    pending.RequestedAt,
                    pending.ExpiresAt,
                    status = pending.Status.ToString()
                });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.phone-change.pending-current")));

        phoneChange.MapGet("/pending/{requestId:guid}", async Task<IResult> (
            Guid requestId,
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentAccountId(httpContext.User, out var accountId))
                return Results.Unauthorized();

            var service = services.GetService<ChangeStudentPhoneNumberService>();
            if (service is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var pending = await service.GetPendingAsync(accountId, requestId, cancellationToken);
            return pending is null
                ? Results.NotFound()
                : Results.Ok(new
                {
                    pending.Id,
                    newPhoneNumberE164 = MaskPhoneNumber(pending.NewPhoneNumberE164),
                    deviceLabel = pending.DeviceLabel,
                    pending.RequestedAt,
                    pending.ExpiresAt,
                    status = pending.Status.ToString()
                });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.phone-change.pending")));

        phoneChange.MapPost("/cancel", async Task<IResult> (
            CancelStudentPhoneChangeRequest request,
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentAccountId(httpContext.User, out var accountId))
                return Results.Unauthorized();

            var service = services.GetService<ChangeStudentPhoneNumberService>();
            if (service is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var cancelled = await service.CancelAsync(accountId, request.RequestId, cancellationToken);
            return cancelled ? Results.NoContent() : Results.Conflict(
                new { message = "The phone-change request is unavailable or has expired." });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.phone-change.cancel")));

        phoneChange.MapPost("/confirm", async Task<IResult> (
            ConfirmStudentPhoneChangeRequest request,
            HttpContext httpContext,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetStudentAccountId(httpContext.User, out var accountId))
                return Results.Unauthorized();

            var service = services.GetService<ChangeStudentPhoneNumberService>();
            if (service is null)
                return Results.Problem(title: "Identity service is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

            var changed = await service.ConfirmAsync(
                accountId, request.RequestId, request.CurrentPhoneCode, request.NewPhoneCode, cancellationToken);

            return changed
                ? Results.Ok(new { changed = true, message = "Phone number changed. Sign in again with the new number." })
                : Results.BadRequest(new { changed = false, message = "The verification codes or phone-change request are invalid or expired." });
        }).AddEndpointFilter(new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentSubject("student.phone-change.confirm")));

        return endpoints;
    }

    private static string MaskPhoneNumber(string phoneNumberE164) =>
        phoneNumberE164.Length >= 7
            ? phoneNumberE164[..4] + new string('*', phoneNumberE164.Length - 7) + phoneNumberE164[^3..]
            : "****";

    private static bool TryGetStudentAccountId(ClaimsPrincipal principal, out Guid accountId)
    {
        var subject = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out accountId) && accountId != Guid.Empty;
    }

    private static bool IsSqlServerDeadlock(Exception exception) =>
        exception is SqlException { Number: 1205 } ||
        exception.GetBaseException() is SqlException { Number: 1205 };

    public sealed record RegisterStudentRequest(string PhoneNumberE164);
    public sealed record VerifyStudentPhoneRequest(string PhoneNumberE164, string Code);
    public sealed record SignInRequestCode(string PhoneNumberE164);
    public sealed record SignInVerifyCode(string PhoneNumberE164, string Code, string? DeviceLabel);
    public sealed record RefreshSessionRequest(string RefreshToken, Guid RefreshRequestId);
    public sealed record LogoutSessionRequest(string RefreshToken);
    public sealed record ChangeStudentPhoneRequestCode(string NewPhoneNumberE164, string? DeviceLabel);
    public sealed record ConfirmStudentPhoneChangeRequest(
        Guid RequestId,
        string CurrentPhoneCode,
        string NewPhoneCode);
    public sealed record CancelStudentPhoneChangeRequest(Guid RequestId);
}
