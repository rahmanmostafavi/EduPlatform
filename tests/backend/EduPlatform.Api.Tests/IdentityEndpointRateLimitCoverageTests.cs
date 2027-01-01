using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using EduPlatform.Api.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
        var otpIssuanceIndexes = new HashSet<int> { 0, 2, 6 };
        for (var index = 0; index < store.Batches.Length; index++)
        {
            var buckets = store.Batches[index];
            Assert.Equal(otpIssuanceIndexes.Contains(index) ? 8 : 4, buckets.Length);
            Assert.Equal("identity.network.v1", buckets[0].PolicyId);
            Assert.Equal("identity.global.v1", buckets[3].PolicyId);
            if (otpIssuanceIndexes.Contains(index))
            {
                Assert.Equal("otp.phone.hour.v1", buckets[4].PolicyId);
                Assert.Equal("otp.phone.day.v1", buckets[5].PolicyId);
                Assert.Equal("otp.account.day.v1", buckets[6].PolicyId);
                Assert.Equal("otp.global.day.v1", buckets[7].PolicyId);
            }
        }
    }

    [Fact]
    public async Task AuthenticatedAdministratorIdentityRoutesUseTheDistributedStore()
    {
        var store = new RecordingRateLimitStore();
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityRateLimitStore>(store);
                services.AddSingleton<IStartupFilter, LoopbackAddressStartupFilter>();
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                    TestAuthenticationHandler.SchemeName, _ => { });
                services.Replace(ServiceDescriptor.Singleton<IAuthorizationPolicyProvider, TestAuthorizationPolicyProvider>());
            }));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(TestAuthenticationHandler.SchemeName, "test");

        var requests = new Func<Task<HttpResponseMessage>>[]
        {
            () => client.PostAsync("/api/v1/admin-auth/session/logout-all", content: null),
            () => client.GetAsync("/api/v1/admin-auth/sessions"),
            () => client.PostAsJsonAsync("/api/v1/admin-auth/mfa/replacement/begin",
                new { password = "test", currentTotpCode = "000000", recoveryCode = (string?)null }),
            () => client.PostAsJsonAsync("/api/v1/admin-auth/mfa/replacement/confirm",
                new { password = "test", currentTotpCode = "000000", recoveryCode = (string?)null,
                    newTotpCode = "000000", deviceLabel = (string?)null, recoveryHandle = (string?)null }),
            () => client.GetAsync("/api/v1/admin-auth/me/permissions")
        };

        foreach (var send in requests)
        {
            using var response = await send();
        }

        Assert.Equal(requests.Length, store.CallCount);
        Assert.All(store.Batches, buckets =>
        {
            Assert.Equal(4, buckets.Length);
            Assert.Equal("identity.identifier.v1", buckets[1].PolicyId);
            Assert.StartsWith("identity.action.admin.", buckets[2].PolicyId);
        });
    }

    [Fact]
    public async Task AnonymousPaymentCallbackUsesTheDistributedRateLimitStore()
    {
        var store = new RecordingRateLimitStore();
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityRateLimitStore>(store);
                services.AddSingleton<IStartupFilter, LoopbackAddressStartupFilter>();
            }));
        using var client = factory.CreateClient();

        var attemptId = Guid.NewGuid();
        using var response = await client.PostAsJsonAsync(
            $"/api/v1/payments/attempts/{attemptId:D}/confirm",
            new { callbackData = new Dictionary<string, string>() });

        // The test host has no payment database/provider registration, so the endpoint
        // returns 503 after the rate-limit filter has successfully consumed its buckets.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, store.CallCount);
        var buckets = Assert.Single(store.Batches);
        Assert.Equal(4, buckets.Length);
        Assert.Equal("identity.network.v1", buckets[0].PolicyId);
        Assert.Equal("identity.identifier.v1", buckets[1].PolicyId);
        Assert.Equal(attemptId.ToString("N"), buckets[1].PartitionKey);
        Assert.Equal("identity.action.payment.confirm", buckets[2].PolicyId);
        Assert.Equal("identity.global.v1", buckets[3].PolicyId);
    }

    [Fact]
    public async Task AuthenticatedPaymentInitiationUsesTheDistributedRateLimitStore()
    {
        var store = new RecordingRateLimitStore();
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityRateLimitStore>(store);
                services.AddSingleton<IStartupFilter, LoopbackAddressStartupFilter>();
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = StudentTestAuthenticationHandler.SchemeName;
                    options.DefaultChallengeScheme = StudentTestAuthenticationHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, StudentTestAuthenticationHandler>(
                    StudentTestAuthenticationHandler.SchemeName, _ => { });
            }));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(StudentTestAuthenticationHandler.SchemeName, "test");

        using var response = await client.PostAsJsonAsync("/api/v1/payments/attempts",
            new { purchaseId = Guid.NewGuid(), providerCode = "gateway-x", idempotencyKey = "test-key" });

        // Payment dependencies are intentionally absent in this test host. The request
        // reaches the configured rate limiter before the endpoint returns fail-closed 503.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, store.CallCount);
        var buckets = Assert.Single(store.Batches);
        Assert.Equal(4, buckets.Length);
        Assert.Equal("identity.network.v1", buckets[0].PolicyId);
        Assert.Equal("identity.identifier.v1", buckets[1].PolicyId);
        Assert.Equal(StudentTestAuthenticationHandler.StudentId.ToString("N"), buckets[1].PartitionKey);
        Assert.Equal("identity.action.payment.start", buckets[2].PolicyId);
        Assert.Equal("identity.global.v1", buckets[3].PolicyId);
    }

    private sealed class TestAuthorizationPolicyProvider(IOptions<AuthorizationOptions> options)
        : DefaultAuthorizationPolicyProvider(options)
    {
        public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName) =>
            policyName.StartsWith(AdminPermissionPolicyProvider.PolicyPrefix, StringComparison.Ordinal)
                ? GetDefaultPolicyAsync()
                : base.GetPolicyAsync(policyName);
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "IdentityRateLimitTest";
        private static readonly Guid AdminId = Guid.Parse("d2b63f6e-7b6e-4e8d-aeb7-bd4b8e4a5c10");
        private static readonly Guid SessionId = Guid.Parse("4b2a2a12-9b9d-4c7f-9f4c-9e1d6a2c3b40");

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new[]
            {
                new Claim("account_type", "admin"),
                new Claim(ClaimTypes.NameIdentifier, AdminId.ToString()),
                new Claim("sid", SessionId.ToString()),
                new Claim(ClaimTypes.Role, "Admin")
            };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(principal, Scheme.Name)));
        }
    }

    private sealed class StudentTestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "PaymentRateLimitStudentTest";
        public static readonly Guid StudentId = Guid.Parse("8c36f40a-3e1b-4a7b-9f10-2a9f70f9c641");
        private static readonly Guid SessionId = Guid.Parse("c18c2d4a-3c6a-4db5-9e17-7f1d4e8a2b63");

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new[]
            {
                new Claim("account_type", "student"),
                new Claim(ClaimTypes.NameIdentifier, StudentId.ToString()),
                new Claim("sid", SessionId.ToString())
            };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(principal, Scheme.Name)));
        }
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
        private readonly ConcurrentQueue<IdentityRateLimitBucket[]> _batches = new();
        private int _callCount;

        public int CallCount => Volatile.Read(ref _callCount);
        public IdentityRateLimitBucket[][] Batches => _batches.ToArray();

        public Task<bool> TryConsumeAsync(
            IReadOnlyCollection<IdentityRateLimitBucket> buckets,
            CancellationToken cancellationToken)
        {
            _batches.Enqueue(buckets.ToArray());
            Interlocked.Increment(ref _callCount);
            return Task.FromResult(true);
        }
    }
}
