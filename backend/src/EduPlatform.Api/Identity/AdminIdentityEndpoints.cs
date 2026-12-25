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
            AdminSignInRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<AdminSignInService>() is null ||
                services.GetService<AccessTokenIssuer>() is null)
                return Results.Problem(title: "Administrator identity or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var session = await services.GetRequiredService<AdminSignInService>()
                .SignInAsync(request.Username, request.Password, request.TotpCode, request.DeviceLabel, cancellationToken);
            if (session is null) return Results.Unauthorized();

            var accessToken = services.GetRequiredService<AccessTokenIssuer>()
                .IssueAdmin(session.AdminAccountId, session.SessionId);
            return Results.Ok(new
            {
                session.SessionId,
                session.RefreshToken,
                refreshTokenExpiresAt = session.ExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt
            });
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/session/refresh", async Task<IResult> (
            AdminRefreshSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<AccessTokenIssuer>() is null ||
                services.GetService<AdminSessionService>() is null)
                return Results.Problem(title: "Administrator session or token signing is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var rotated = await services.GetRequiredService<AdminSessionService>()
                .RotateAsync(request.RefreshToken, cancellationToken);
            if (rotated is null) return Results.Unauthorized();

            var accessToken = services.GetRequiredService<AccessTokenIssuer>()
                .IssueAdmin(rotated.AdminAccountId, rotated.SessionId);
            return Results.Ok(new
            {
                rotated.SessionId,
                rotated.RefreshToken,
                refreshTokenExpiresAt = rotated.ExpiresAt,
                accessToken = accessToken.Token,
                accessTokenExpiresAt = accessToken.ExpiresAt
            });
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        group.MapPost("/session/logout", async Task<IResult> (
            AdminLogoutSessionRequest request,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            if (services.GetService<AdminSessionService>() is null)
                return Results.Problem(title: "Administrator session service is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            var revoked = await services.GetRequiredService<AdminSessionService>()
                .RevokeByRefreshTokenAsync(request.RefreshToken, cancellationToken);
            return revoked ? Results.NoContent() : Results.Unauthorized();
        }).AllowAnonymous().RequireRateLimiting("identity-otp");

        return endpoints;
    }

    public sealed record AdminSignInRequest(string Username, string Password, string TotpCode, string? DeviceLabel);
    public sealed record AdminRefreshSessionRequest(string RefreshToken);
    public sealed record AdminLogoutSessionRequest(string RefreshToken);
}
