using System.Security.Claims;
using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace EduPlatform.Api.Identity;

/// <summary>
/// Identifies the already-bound request value used for the account/credential bucket.
/// The extractor is application-owned; request data cannot select limits or policy names.
/// </summary>
public sealed record IdentityRateLimitDescriptor(
    string ActionId,
    Func<EndpointFilterInvocationContext, string?> IdentifierExtractor);

public static class IdentityRateLimitDescriptors
{
    public static IdentityRateLimitDescriptor StudentPhone(string actionId) =>
        new(actionId, context => FindRequest<IdentityEndpoints.RegisterStudentRequest>(context)?.PhoneNumberE164
            ?? FindRequest<IdentityEndpoints.VerifyStudentPhoneRequest>(context)?.PhoneNumberE164
            ?? FindRequest<IdentityEndpoints.SignInRequestCode>(context)?.PhoneNumberE164
            ?? FindRequest<IdentityEndpoints.SignInVerifyCode>(context)?.PhoneNumberE164);

    public static IdentityRateLimitDescriptor TeacherPhone(string actionId) =>
        new(actionId, context => FindRequest<TeacherIdentityEndpoints.TeacherSignInRequestCode>(context)?.PhoneNumberE164
            ?? FindRequest<TeacherIdentityEndpoints.TeacherSignInVerifyCode>(context)?.PhoneNumberE164);

    public static IdentityRateLimitDescriptor AdminUsername(string actionId) =>
        new(actionId, context =>
        {
            var username = FindRequest<AdminIdentityEndpoints.AdminSignInRequest>(context)?.Username
                ?? FindRequest<AdminIdentityEndpoints.AdminRecoverySignInRequest>(context)?.Username;
            return string.IsNullOrWhiteSpace(username) ? null : username.Trim().ToUpperInvariant();
        });

    public static IdentityRateLimitDescriptor RefreshCredential(string actionId) =>
        new(actionId, context =>
            FindRequest<IdentityEndpoints.RefreshSessionRequest>(context)?.RefreshToken
            ?? FindRequest<IdentityEndpoints.LogoutSessionRequest>(context)?.RefreshToken
            ?? FindRequest<TeacherIdentityEndpoints.TeacherRefreshSessionRequest>(context)?.RefreshToken
            ?? FindRequest<TeacherIdentityEndpoints.TeacherLogoutSessionRequest>(context)?.RefreshToken
            ?? FindRequest<AdminIdentityEndpoints.AdminRefreshSessionRequest>(context)?.RefreshToken
            ?? FindRequest<AdminIdentityEndpoints.AdminLogoutSessionRequest>(context)?.RefreshToken);

    public static IdentityRateLimitDescriptor AdminSubject(string actionId) =>
        new(actionId, context =>
        {
            var user = context.HttpContext.User;
            if (!string.Equals(user.FindFirstValue("account_type"), "admin", StringComparison.Ordinal))
                return null;

            var subject = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            return Guid.TryParse(subject, out var id) && id != Guid.Empty ? id.ToString("N") : null;
        });

    private static T? FindRequest<T>(EndpointFilterInvocationContext context) where T : class =>
        context.Arguments.OfType<T>().SingleOrDefault();
}

/// <summary>
/// Applies network, identifier, action, and global limits as one atomic SQL operation.
/// A missing store, identifier, source address, or SQL configuration fails closed.
/// </summary>
public sealed class DistributedIdentityRateLimitFilter(IdentityRateLimitDescriptor descriptor) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var address = httpContext.Connection.RemoteIpAddress;
        var identifier = descriptor.IdentifierExtractor(context);

        if (address is null || string.IsNullOrWhiteSpace(identifier) || identifier.Length > 512)
            return Results.Problem(
                title: "Identity protection is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);

        var store = httpContext.RequestServices.GetService<IIdentityRateLimitStore>();
        var limits = httpContext.RequestServices.GetService<IOptions<IdentityRateLimitOptions>>()?.Value;
        if (store is null || limits is null || !limits.IsValid)
            return Results.Problem(
                title: "Identity protection is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);

        var buckets = new[]
        {
            new IdentityRateLimitBucket("identity.network.v1", address.ToString(),
                limits.NetworkWindowSeconds, limits.NetworkPermitLimit),
            new IdentityRateLimitBucket("identity.identifier.v1", identifier,
                limits.IdentifierWindowSeconds, limits.IdentifierPermitLimit),
            new IdentityRateLimitBucket("identity.action." + descriptor.ActionId, "all",
                limits.ActionWindowSeconds, limits.ActionPermitLimit),
            new IdentityRateLimitBucket("identity.global.v1", "all",
                limits.GlobalWindowSeconds, limits.GlobalPermitLimit)
        };

        bool allowed;
        try
        {
            allowed = await store.TryConsumeAsync(buckets, httpContext.RequestAborted);
        }
        catch (OperationCanceledException) when (httpContext.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Do not expose SQL, configuration, HMAC, or identifier details to the caller.
            return Results.Problem(
                title: "Identity protection is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return allowed
            ? await next(context)
            : Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }
}
