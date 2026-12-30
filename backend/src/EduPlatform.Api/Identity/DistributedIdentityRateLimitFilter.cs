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
            return Results.Problem(
                title: "Identity protection is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return allowed
            ? await next(context)
            : Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }
}
