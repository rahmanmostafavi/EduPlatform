using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace EduPlatform.Api.Identity;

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

        var actionWindowSeconds = descriptor.IsPaymentCallback
            ? limits.PaymentCallbackWindowSeconds
            : limits.ActionWindowSeconds;
        var actionPermitLimit = descriptor.IsPaymentCallback
            ? limits.PaymentCallbackPermitLimit
            : limits.ActionPermitLimit;

        var buckets = new List<IdentityRateLimitBucket>
        {
            new("identity.network.v1", address.ToString(),
                limits.NetworkWindowSeconds, limits.NetworkPermitLimit),
            new("identity.identifier.v1", identifier,
                limits.IdentifierWindowSeconds, limits.IdentifierPermitLimit),
            new("identity.action." + descriptor.ActionId, "all",
                actionWindowSeconds, actionPermitLimit),
            new("identity.global.v1", "all",
                limits.GlobalWindowSeconds, limits.GlobalPermitLimit)
        };

        if (descriptor.IsOtpIssuance)
        {
            var otpDestination = descriptor.OtpDestinationExtractor?.Invoke(context) ?? identifier;
            if (string.IsNullOrWhiteSpace(otpDestination) || otpDestination.Length > 512)
                return Results.Problem(
                    title: "OTP protection is temporarily unavailable.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            // SqlOneTimePasswordService independently enforces the 60-second
            // per-phone cooldown. These extra shared quotas cover longer windows.
            buckets.Add(new("otp.phone.hour.v1", otpDestination, 3600,
                limits.OtpPhoneHourPermitLimit));
            buckets.Add(new("otp.phone.day.v1", otpDestination, 86400,
                limits.OtpPhoneDayPermitLimit));
            // For phone-change, the base identifier is the authenticated student
            // account, preventing repeated two-recipient sends to different numbers.
            buckets.Add(new("otp.account.day.v1", identifier, 86400,
                limits.OtpPhoneDayPermitLimit));
            buckets.Add(new("otp.global.day.v1", "all", 86400,
                limits.OtpGlobalDayRequestLimit));
        }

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
            return Results.Problem(
                title: "Identity protection is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return allowed
            ? await next(context)
            : Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }
}
