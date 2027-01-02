using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using EduPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class StudentPhoneChangeRateLimitCoverageTests
{
    [Fact]
    public async Task BothAuthenticatedPhoneChangeRoutesUseDistributedRateLimitStore()
    {
        var store = new RecordingRateLimitStore();
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityRateLimitStore>(store);
                services.AddSingleton<IStartupFilter, LoopbackAddressStartupFilter>();
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = StudentAuthenticationHandler.SchemeName;
                    options.DefaultChallengeScheme = StudentAuthenticationHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, StudentAuthenticationHandler>(
                    StudentAuthenticationHandler.SchemeName, _ => { });
            }));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(StudentAuthenticationHandler.SchemeName, "test");

        using var requestCode = await client.PostAsJsonAsync(
            "/api/v1/identity/phone/change/request-code",
            new { newPhoneNumberE164 = "+989123456780" });
        using var confirm = await client.PostAsJsonAsync(
            "/api/v1/identity/phone/change/confirm",
            new
            {
                requestId = Guid.NewGuid(),
                currentPhoneCode = "123456",
                newPhoneCode = "654321"
            });
        using var cancel = await client.PostAsJsonAsync(
            "/api/v1/identity/phone/change/cancel",
            new { requestId = Guid.NewGuid() });
        using var pending = await client.GetAsync(
            "/api/v1/identity/phone/change/pending");
        using var pendingById = await client.GetAsync(
            $"/api/v1/identity/phone/change/pending/{Guid.NewGuid()}");

        // The application service is intentionally absent in this test host.
        // Every route must fail closed, after consuming its account-scoped policy.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, requestCode.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, confirm.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, pending.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, pendingById.StatusCode);
        Assert.Equal(5, store.Batches.Count);
        Assert.Equal(8, store.Batches[0].Length);
        Assert.Equal(4, store.Batches[1].Length);
        var requestBuckets = store.Batches[0];
        Assert.Equal("identity.network.v1", requestBuckets[0].PolicyId);
        Assert.Equal("identity.identifier.v1", requestBuckets[1].PolicyId);
        Assert.Equal(StudentAuthenticationHandler.StudentId.ToString("N"), requestBuckets[1].PartitionKey);
        Assert.StartsWith("identity.action.student.phone-change.", requestBuckets[2].PolicyId);
        Assert.Equal("identity.global.v1", requestBuckets[3].PolicyId);
        Assert.Equal("+989123456780", requestBuckets[4].PartitionKey);
        Assert.Equal("otp.phone.hour.v1", requestBuckets[4].PolicyId);
        Assert.Equal("otp.phone.day.v1", requestBuckets[5].PolicyId);
        Assert.Equal(StudentAuthenticationHandler.StudentId.ToString("N"), requestBuckets[6].PartitionKey);
        Assert.Equal("otp.account.day.v1", requestBuckets[6].PolicyId);
        Assert.Equal("otp.global.day.v1", requestBuckets[7].PolicyId);
    }

    private sealed class StudentAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "StudentPhoneChangeRateLimitTest";
        public static readonly Guid StudentId = Guid.Parse("3f4e8a2c-9a7b-4d51-8f31-1d6c9e2b7a40");

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new[]
            {
                new Claim("account_type", "student"),
                new Claim(ClaimTypes.NameIdentifier, StudentId.ToString()),
                new Claim("sid", Guid.NewGuid().ToString())
            };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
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
        private readonly List<IdentityRateLimitBucket[]> _batches = [];
        public IReadOnlyList<IdentityRateLimitBucket[]> Batches => _batches;

        public Task<bool> TryConsumeAsync(
            IReadOnlyCollection<IdentityRateLimitBucket> buckets,
            CancellationToken cancellationToken)
        {
            _batches.Add(buckets.ToArray());
            return Task.FromResult(true);
        }
    }
}
