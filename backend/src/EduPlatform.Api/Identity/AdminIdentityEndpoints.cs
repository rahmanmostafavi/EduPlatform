using System.Security.Claims;
using EduPlatform.Api.Auth;
using EduPlatform.Application.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace EduPlatform.Api.Identity;

public static class AdminIdentityEndpoints
{
    public static IEndpointRouteBuilder MapAdminIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin-auth").WithTags("Administrator Identity");

        group.MapPost("/sign-in", async Task<IResult> (
            AdminSignInRequest request, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (services.GetService<AdminSignInService>() is null || services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Administrator identity or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<AdminSignInService>()
                .SignInAsync(request.Username, request.Password, request.TotpCode, request.DeviceLabel, cancellationToken);
            if (session is null) return Results.Unauthorized();
            return CreateTokenResponse(session.AdminAccountId, session.SessionId, session.RefreshToken, session.ExpiresAt, services);
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/sign-in/recovery", async Task<IResult> (
            AdminRecoverySignInRequest request, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (services.GetService<AdminSignInService>() is null || services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Administrator identity or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<AdminSignInService>()
                .SignInWithRecoveryCodeAsync(request.Username, request.Password, request.RecoveryCode,
                    request.DeviceLabel, cancellationToken);
            if (session is null) return Results.Unauthorized();
            return CreateTokenResponse(session.AdminAccountId, session.SessionId, session.RefreshToken, session.ExpiresAt, services);
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/session/refresh", async Task<IResult> (
            AdminRefreshSessionRequest request, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (services.GetService<AccessTokenIssuer>() is null || services.GetService<AdminSessionService>() is null)
                return Results.Problem(title: "Administrator session or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var rotated = await services.GetRequiredService<AdminSessionService>()
                .RotateAsync(request.RefreshToken, cancellationToken);
            if (rotated is null) return Results.Unauthorized();
            return CreateTokenResponse(rotated.AdminAccountId, rotated.SessionId, rotated.RefreshToken, rotated.ExpiresAt, services);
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

        group.MapGet("/me/permissions", async Task<IResult> (
            ClaimsPrincipal user, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            if (!string.Equals(user.FindFirstValue("account_type"), "admin", StringComparison.Ordinal))
                return Results.Forbid();
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out var adminId))
                return Results.Forbid();
            if (!Guid.TryParse(user.FindFirstValue("sid"), out var sessionId))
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

    private static IResult CreateTokenResponse(
        Guid adminAccountId, Guid sessionId, string refreshToken, DateTimeOffset refreshTokenExpiresAt,
        IServiceProvider services)
    {
        var accessToken = services.GetRequiredService<AccessTokenIssuer>().IssueAdmin(adminAccountId, sessionId);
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
}
