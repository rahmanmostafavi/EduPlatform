using System.Net;
using System.Security.Claims;
using EduPlatform.Api.Identity;
using EduPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class DistributedIdentityRateLimitFilterTests
{
    [Fact]
    public async Task AllowedRequestConsumesAllFourBucketsBeforeInvokingEndpoint()
    {
        var store = new RecordingRateLimitStore(allowed: true);
        var context = CreateContext(store, IPAddress.Parse("192.0.2.10"),
            new IdentityEndpoints.RegisterStudentRequest("+989123456789"));
        var invoked = false;
        EndpointFilterDelegate next = _ =>
        {
            invoked = true;
            return ValueTask.FromResult<object?>(Results.Ok());
        };

        var filter = new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentPhone("student.register"));
        var result = await filter.InvokeAsync(context, next);

        Assert.True(invoked);
        Assert.Equal(4, store.Buckets.Length);
        Assert.Equal("identity.network.v1", store.Buckets[0].PolicyId);
        Assert.Equal("192.0.2.10", store.Buckets[0].PartitionKey);
        Assert.Equal("identity.identifier.v1", store.Buckets[1].PolicyId);
        Assert.Equal("+989123456789", store.Buckets[1].PartitionKey);
        Assert.Equal("identity.action.student.register", store.Buckets[2].PolicyId);
        Assert.Equal("identity.global.v1", store.Buckets[3].PolicyId);
        Assert.IsAssignableFrom<IResult>(result);
    }

    [Fact]
    public async Task RejectedBucketBatchReturns429WithoutInvokingEndpoint()
    {
        var store = new RecordingRateLimitStore(allowed: false);
        var context = CreateContext(store, IPAddress.Loopback,
            new IdentityEndpoints.SignInRequestCode("+989123456789"));
        var invoked = false;
        EndpointFilterDelegate next = _ =>
        {
            invoked = true;
            return ValueTask.FromResult<object?>(Results.Ok());
        };

        var filter = new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentPhone("student.sign-in.request-code"));
        var result = Assert.IsAssignableFrom<IResult>(await filter.InvokeAsync(context, next));
        var response = CreateResultContext();
        await result.ExecuteAsync(response);

        Assert.Equal(StatusCodes.Status429TooManyRequests, response.Response.StatusCode);
        Assert.False(invoked);
    }

    [Fact]
    public async Task MissingIdentifierFailsClosedBeforeStoreAccess()
    {
        var store = new RecordingRateLimitStore(allowed: true);
        var context = CreateContext(store, IPAddress.Loopback, new object());
        var filter = new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentPhone("student.register"));

        var result = Assert.IsAssignableFrom<IResult>(
            await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>(Results.Ok())));
        var response = CreateResultContext();
        await result.ExecuteAsync(response);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.Response.StatusCode);
        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task StoreFailureReturns503WithoutInvokingEndpoint()
    {
        var services = new ServiceCollection()
            .AddSingleton<IIdentityRateLimitStore>(new FailingRateLimitStore())
            .AddLogging()
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        var context = new TestInvocationContext(
            httpContext, new IdentityEndpoints.RegisterStudentRequest("+989123456789"));
        var invoked = false;
        var filter = new DistributedIdentityRateLimitFilter(
            IdentityRateLimitDescriptors.StudentPhone("student.register"));

        var result = Assert.IsAssignableFrom<IResult>(await filter.InvokeAsync(context, _ =>
        {
            invoked = true;
            return ValueTask.FromResult<object?>(Results.Ok());
        }));
        var response = CreateResultContext();
        await result.ExecuteAsync(response);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.Response.StatusCode);
        Assert.False(invoked);
    }

    [Fact]
    public void AdministratorUsernameUsesTheSameCanonicalizationAsIdentityLookup()
    {
        var context = CreateContext(new RecordingRateLimitStore(true), IPAddress.Loopback,
            new AdminIdentityEndpoints.AdminSignInRequest("  AdMiN  ", "password", "123456", null));

        var descriptor = IdentityRateLimitDescriptors.AdminUsername("admin.sign-in");
        Assert.Equal("ADMIN", descriptor.IdentifierExtractor(context));
    }

    [Fact]
    public void AdministratorSubjectBucketRequiresAdminAccountAndCanonicalGuid()
    {
        var subject = Guid.NewGuid();
        var context = CreateContext(new RecordingRateLimitStore(true), IPAddress.Loopback, new object());
        context.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("account_type", "admin"),
            new Claim(ClaimTypes.NameIdentifier, subject.ToString())
        ], "test"));

        var descriptor = IdentityRateLimitDescriptors.AdminSubject("admin.mfa.replacement.begin");
        Assert.Equal(subject.ToString("N"), descriptor.IdentifierExtractor(context));

        context.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("account_type", "student"),
            new Claim(ClaimTypes.NameIdentifier, subject.ToString())
        ], "test"));
        Assert.Null(descriptor.IdentifierExtractor(context));
    }

    private static DefaultHttpContext CreateResultContext() => new()
    {
        RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider()
    };

    private static TestInvocationContext CreateContext(
        RecordingRateLimitStore store, IPAddress? address, params object[] arguments)
    {
        var services = new ServiceCollection()
            .AddSingleton<IIdentityRateLimitStore>(store)
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Connection.RemoteIpAddress = address;
        return new TestInvocationContext(httpContext, arguments);
    }

    private sealed class FailingRateLimitStore : IIdentityRateLimitStore
    {
        public Task<bool> TryConsumeAsync(
            IReadOnlyCollection<IdentityRateLimitBucket> buckets,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("simulated shared-store outage");
    }

    private sealed class RecordingRateLimitStore(bool allowed) : IIdentityRateLimitStore
    {
        public int CallCount { get; private set; }
        public IdentityRateLimitBucket[] Buckets { get; private set; } =
            Array.Empty<IdentityRateLimitBucket>();

        public Task<bool> TryConsumeAsync(
            IReadOnlyCollection<IdentityRateLimitBucket> buckets,
            CancellationToken cancellationToken)
        {
            CallCount++;
            Buckets = buckets.ToArray();
            return Task.FromResult(allowed);
        }
    }

    private sealed class TestInvocationContext(HttpContext httpContext, params object[] arguments)
        : EndpointFilterInvocationContext
    {
        public override HttpContext HttpContext { get; } = httpContext;
        public override IList<object?> Arguments { get; } = arguments.Cast<object?>().ToList();
        public override T GetArgument<T>(int index) => (T)Arguments[index]!;
    }
}
