using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using EduPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class IdentityEndpointRateLimitCoverageTests
{
    [Fact]
    public async Task EveryAnonymousStudentTeacherAndAdministratorIdentityRouteUsesTheDistributedStore()
    {
        var store = new RecordingRateLimitStore();
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityRateLimitStore>(store);
                services.AddSingleton<IStartupFilter, LoopbackAddressStartupFilter>();
            }));
        using var client = factory.CreateClient();

        var requests = new Func<Task<HttpResponseMessage>>[]
        {
            () => client.PostAsJsonAsync("/api/v1/identity/register",
                new { phoneNumberE164 = "+989123456789" }),
            () => client.PostAsJsonAsync("/api/v1/identity/verify-phone",
                new { phoneNumberE164 = "+989123456789", code = "123456" }),
            () => client.PostAsJsonAsync("/api/v1/identity/sign-in/request-code",
                new { phoneNumberE164 = "+989123456789" }),
            () => client.PostAsJsonAsync("/api/v1/identity/sign-in/verify-code",
                new { phoneNumberE164 = "+989123456789", code = "123456", deviceLabel = "test" }),
            () => client.PostAsJsonAsync("/api/v1/identity/session/refresh",
                new { refreshToken = "student-refresh-token" }),
            () => client.PostAsJsonAsync("/api/v1/identity/session/logout",
                new { refreshToken = "student-refresh-token" }),

            () => client.PostAsJsonAsync("/api/v1/teacher-auth/sign-in/request-code",
                new { phoneNumberE164 = "+989123456780" }),
            () => client.PostAsJsonAsync("/api/v1/teacher-auth/sign-in/verify-code",
                new { phoneNumberE164 = "+989123456780", code = "123456", deviceLabel = "test" }),
            () => client.PostAsJsonAsync("/api/v1/teacher-auth/session/refresh",
                new { refreshToken = "teacher-refresh-token" }),
            () => client.PostAsJsonAsync("/api/v1/teacher-auth/session/logout",
                new { refreshToken = "teacher-refresh-token" }),

            () => client.PostAsJsonAsync("/api/v1/admin-auth/sign-in",
                new { username = "admin", password = "invalid", totpCode = "000000", deviceLabel = "test" }),
            () => client.PostAsJsonAsync("/api/v1/admin-auth/sign-in/recovery",
                new { username = "admin", password = "invalid", recoveryCode = "invalid", deviceLabel = "test" }),
            () => client.PostAsJsonAsync("/api/v1/admin-auth/session/refresh",
                new { refreshToken = "admin-refresh-token" }),
            () => client.PostAsJsonAsync("/api/v1/admin-auth/session/logout",
                new { refreshToken = "admin-refresh-token" })
        };

        foreach (var send in requests)
        {
            using var response = await send();
        }

        Assert.Equal(requests.Length, store.CallCount);
        Assert.All(store.Batches, buckets =>
        {
            Assert.Equal(4, buckets.Length);
            Assert.Equal("identity.network.v1", buckets[0].PolicyId);
            Assert.Equal("identity.global.v1", buckets[3].PolicyId);
        });
    }

    private sealed class LoopbackAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Loopback;
                await nextMiddleware();
            });
            next(app);
        };
    }

    private sealed class RecordingRateLimitStore : IIdentityRateLimitStore
    {
        private readonly ConcurrentBag<IdentityRateLimitBucket[]> _batches = new();
        private int _callCount;

        public int CallCount => Volatile.Read(ref _callCount);
        public IdentityRateLimitBucket[][] Batches => _batches.ToArray();

        public Task<bool> TryConsumeAsync(
            IReadOnlyCollection<IdentityRateLimitBucket> buckets,
            CancellationToken cancellationToken)
        {
            _batches.Add(buckets.ToArray());
            Interlocked.Increment(ref _callCount);
            return Task.FromResult(true);
        }
    }
}
