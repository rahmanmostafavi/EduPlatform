using System.Security.Claims;
using EduPlatform.Api.Auth;
using EduPlatform.Application.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

namespace EduPlatform.Api.Identity;

public static class AdminIdentityEndpoints
{
    public static IEndpointRouteBuilder MapAdminIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin-auth").WithTags("Administrator Identity");

        group.MapPost("/sign-in", async Task<IResult> (
            AdminSignInRequest request, HttpContext httpContext, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (request.DeviceLabel?.Length > 120)
                return Results.BadRequest(new { error = "Device label must not exceed 120 characters." });
            if (services.GetService<AdminSignInService>() is null || services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Administrator identity or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<AdminSignInService>()
                .SignInAsync(request.Username, request.Password, request.TotpCode, request.DeviceLabel, cancellationToken);
            if (session is null) return Results.Unauthorized();
            return CreateTokenResponse(session.AdminAccountId, session.SessionId, session.RefreshToken,
                session.ExpiresAt, services, httpContext, session.RecoveryCodes);
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/sign-in/recovery", async Task<IResult> (
            AdminRecoverySignInRequest request, HttpContext httpContext, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (request.DeviceLabel?.Length > 120)
                return Results.BadRequest(new { error = "Device label must not exceed 120 characters." });
            if (services.GetService<AdminSignInService>() is null || services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Administrator identity or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<AdminSignInService>()
                .SignInWithRecoveryCodeAsync(request.Username, request.Password, request.RecoveryCode,
                    request.DeviceLabel, cancellationToken);
            if (session is null) return Results.Unauthorized();
            return CreateTokenResponse(session.AdminAccountId, session.SessionId, session.RefreshToken,
                session.ExpiresAt, services, httpContext, session.RecoveryCodes);
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/session/refresh", async Task<IResult> (
            AdminRefreshSessionRequest request, HttpContext httpContext, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (services.GetService<AccessTokenIssuer>() is null || services.GetService<AdminSessionService>() is null)
                return Results.Problem(title: "Administrator session or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            RotatedAdminSession? rotated;
            try
            {
                rotated = await services.GetRequiredService<AdminSessionService>()
                    .RotateAsync(request.RefreshToken, cancellationToken);
            }
            catch (Exception exception) when (IsSqlServerDeadlock(exception))
            {
                // A concurrent request may have committed the rotation while this transaction
                // was selected as the deadlock victim. Retrying the old token could be detected
                // as replay and revoke the token family, so require client-side refresh serialization.
                return Results.Conflict(new
                {
                    error = "The administrator session was refreshed concurrently. Use the credentials returned by the successful request, or sign in again."
                });
            }

            if (rotated is null) return Results.Unauthorized();
            return CreateTokenResponse(rotated.AdminAccountId, rotated.SessionId, rotated.RefreshToken, rotated.ExpiresAt, services, httpContext);
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/session/logout", async Task<IResult> (
            AdminLogoutSessionRequest request, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (services.GetService<AdminSessionService>() is null)
                return Results.Problem(title: "Administrator session service is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var revoked = await services.GetRequiredService<AdminSessionService>()
                .RevokeByRefreshTokenAsync(request.RefreshToken, cancellationToken);
            return revoked ? Results.NoContent() : Results.Unauthorized();
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/session/logout-all", async Task<IResult> (
            ClaimsPrincipal user, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (!TryGetAdminIdentity(user, out var adminId, out var sessionId))
                return Results.Forbid();

            var authorization = services.GetService<AdminAuthorizationService>();
            var sessions = services.GetService<AdminSessionService>();
            if (authorization is null || sessions is null)
                return Results.Problem(title: "Administrator session services are not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!await authorization.IsSessionActiveAsync(adminId, sessionId, cancellationToken))
                return Results.Forbid();

            try
            {
                var revokedCount = await sessions.RevokeAllActiveAsync(adminId, sessionId, cancellationToken);
                return Results.Ok(new { revokedSessions = revokedCount });
            }
            catch (Exception exception) when (IsSqlServerDeadlock(exception))
            {
                return Results.Conflict(new { error = "Concurrent session activity prevented sign-out. Retry the request." });
            }
        }).RequireAuthorization().RequireRateLimiting("identity-otp");

        group.MapGet("/sessions", async Task<IResult> (
            ClaimsPrincipal user, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (!TryGetAdminIdentity(user, out var adminId, out var sessionId))
                return Results.Forbid();

            var authorization = services.GetService<AdminAuthorizationService>();
            var sessions = services.GetService<AdminSessionService>();
            if (authorization is null || sessions is null)
                return Results.Problem(title: "Administrator session services are not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!await authorization.IsSessionActiveAsync(adminId, sessionId, cancellationToken))
                return Results.Forbid();

            var activeSessions = await sessions.GetActiveSessionsAsync(adminId, cancellationToken);
            return Results.Ok(new { sessions = activeSessions });
        }).RequireAuthorization();

        group.MapPost("/mfa/replacement/begin", async Task<IResult> (
            AdminMfaReplacementBeginRequest request, ClaimsPrincipal user, HttpContext httpContext, IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetAdminIdentity(user, out var adminId, out var sessionId))
                return Results.Forbid();
            var authorization = services.GetService<AdminAuthorizationService>();
            var replacement = services.GetService<AdminMfaReplacementService>();
            if (authorization is null || replacement is null)
                return Results.Problem(title: "Administrator MFA replacement is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!await authorization.IsSessionActiveAsync(adminId, sessionId, cancellationToken))
                return Results.Forbid();

            try
            {
                var enrollment = await replacement.BeginAsync(adminId, request.Password, request.CurrentTotpCode,
                    request.RecoveryCode, "EduPlatform", cancellationToken);
                SetNoStore(httpContext);
                return Results.Ok(new { enrollment.Secret, enrollment.ProvisioningUri, enrollment.RecoveryHandle });
            }
            catch (InvalidOperationException)
            {
                return Results.Unauthorized();
            }
        }).RequireAuthorization($"{AdminPermissionPolicyProvider.PolicyPrefix}admin.security.manage-mfa")
          .RequireRateLimiting("identity-otp");

        group.MapPost("/mfa/replacement/confirm", async Task<IResult> (
            AdminMfaReplacementConfirmRequest request, ClaimsPrincipal user, HttpContext httpContext, IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (request.DeviceLabel?.Length > 120)
                return Results.BadRequest(new { error = "Device label must not exceed 120 characters." });
            if (!TryGetAdminIdentity(user, out var adminId, out var sessionId))
                return Results.Forbid();
            var authorization = services.GetService<AdminAuthorizationService>();
            var replacement = services.GetService<AdminMfaReplacementService>();
            if (authorization is null || replacement is null || services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Administrator MFA replacement or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!await authorization.IsSessionActiveAsync(adminId, sessionId, cancellationToken))
                return Results.Forbid();

            AdminMfaReplacementResult? result;
            try
            {
                result = await replacement.ConfirmAsync(adminId, request.Password, request.CurrentTotpCode,
                    request.RecoveryCode, request.NewTotpCode, request.DeviceLabel, request.RecoveryHandle, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // A concurrent confirmation may win the account row-version race.
                // The failed transaction is rolled back; report a controlled conflict
                // instead of leaking an unhandled persistence exception as HTTP 500.
                return Results.Conflict(new { error = "The MFA replacement challenge was already changed. Begin a new replacement." });
            }
            catch (Exception exception) when (IsSqlServerDeadlock(exception))
            {
                // The infrastructure transaction is disposed and rolled back before this
                // response is returned. A deadlock victim may safely retry the operation.
                httpContext.Response.Headers.RetryAfter = "1";
                return Results.Problem(
                    title: "Administrator MFA replacement is temporarily unavailable.",
                    detail: "The database canceled this operation due to concurrent activity. Retry the request.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            if (result is null)
            {
                // Capture all ordinary confirmation rejection paths, including validation exits
                // that occur before the service enters its transactional audit scope.
                var audit = services.GetService<ISecurityAuditRepository>();
                if (audit is not null)
                {
                    await audit.AppendAsync(
                        EduPlatform.Domain.Identity.SecurityAuditEvent.Create(
                            DateTimeOffset.UtcNow, "admin.mfa.replacement.confirm.rejected",
                            adminId, sessionId, "rejected", "admin"),
                        cancellationToken);
                }

                return Results.Unauthorized();
            }

            SetNoStore(httpContext);
            var session = result.Session;
            var accessToken = services.GetRequiredService<AccessTokenIssuer>().IssueAdmin(
                session.AdminAccountId, session.SessionId);
            return Results.Ok(new
            {
                sessionId = session.SessionId,
                refreshToken = session.RefreshToken,
                refreshTokenExpiresAt = session.ExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt,
                recoveryCodes = result.RecoveryCodes
            });
        }).RequireAuthorization($"{AdminPermissionPolicyProvider.PolicyPrefix}admin.security.manage-mfa")
          .RequireRateLimiting("identity-otp");

        group.MapPost("/mfa/replacement/result", async Task<IResult> (
            AdminMfaRecoveryResultRequest request, HttpContext httpContext, IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            SetNoStore(httpContext);
            var replacement = services.GetService<AdminMfaReplacementService>();
            var tokenIssuer = services.GetService<AccessTokenIssuer>();
            if (replacement is null || tokenIssuer is null)
                return Results.Problem(title: "Administrator MFA recovery is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var result = await replacement.RetrieveRecoveryResultAsync(request.RecoveryHandle, cancellationToken);
            if (result is null) return Results.Unauthorized();

            var accessToken = tokenIssuer.IssueAdmin(result.AdminAccountId, result.SessionId);
            return Results.Ok(new
            {
                sessionId = result.SessionId,
                refreshToken = result.RefreshToken,
                refreshTokenExpiresAt = result.RefreshTokenExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt,
                recoveryCodes = result.RecoveryCodes
            });
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapGet("/me/permissions", async Task<IResult> (
            ClaimsPrincipal user, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (!TryGetAdminIdentity(user, out var adminId, out var sessionId))
                return Results.Forbid();
            if (services.GetService<AdminAuthorizationService>() is not { } authorizationService)
                return Results.Problem(title: "Administrator authorization storage is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!await authorizationService.IsSessionActiveAsync(adminId, sessionId, cancellationToken))
                return Results.Forbid();

            var permissions = await authorizationService.GetPermissionsAsync(adminId, cancellationToken);
            return Results.Ok(new { permissions });
        }).RequireAuthorization();

        return endpoints;
    }

    private static bool IsSqlServerDeadlock(Exception exception) =>
        exception is SqlException { Number: 1205 } ||
        exception.GetBaseException() is SqlException { Number: 1205 };

    private static void SetNoStore(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store, no-cache, max-age=0";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers.Expires = "0";
    }

    private static bool TryGetAdminIdentity(ClaimsPrincipal user, out Guid adminId, out Guid sessionId)
    {
        adminId = Guid.Empty;
        sessionId = Guid.Empty;
        return string.Equals(user.FindFirstValue("account_type"), "admin", StringComparison.Ordinal) &&
               Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out adminId) &&
               Guid.TryParse(user.FindFirstValue("sid"), out sessionId);
    }

    private static IResult CreateTokenResponse(
        Guid adminAccountId, Guid sessionId, string refreshToken, DateTimeOffset refreshTokenExpiresAt,
        IServiceProvider services, HttpContext httpContext, IReadOnlyList<string>? recoveryCodes = null)
    {
        SetNoStore(httpContext);
        var accessToken = services.GetRequiredService<AccessTokenIssuer>().IssueAdmin(adminAccountId, sessionId);
        if (recoveryCodes is not null)
        {
            return Results.Ok(new
            {
                SessionId = sessionId,
                RefreshToken = refreshToken,
                refreshTokenExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt,
                recoveryCodes
            });
        }

        return Results.Ok(new
        {
            SessionId = sessionId,
            RefreshToken = refreshToken,
            refreshTokenExpiresAt,
            accessToken = accessToken.Token,
            accessTokenExpiresAt = accessToken.ExpiresAt
        });
    }

    public sealed record AdminSignInRequest(string Username, string Password, string TotpCode, string? DeviceLabel);
    public sealed record AdminRecoverySignInRequest(string Username, string Password, string RecoveryCode, string? DeviceLabel);
    public sealed record AdminRefreshSessionRequest(string RefreshToken);
    public sealed record AdminLogoutSessionRequest(string RefreshToken);
    public sealed record AdminMfaReplacementBeginRequest(string Password, string? CurrentTotpCode, string? RecoveryCode);
    public sealed record AdminMfaRecoveryResultRequest(string RecoveryHandle);\n    public sealed record AdminMfaReplacementConfirmRequest(
        string Password, string? CurrentTotpCode, string? RecoveryCode,
        string NewTotpCode, string? DeviceLabel, string? RecoveryHandle);
}
