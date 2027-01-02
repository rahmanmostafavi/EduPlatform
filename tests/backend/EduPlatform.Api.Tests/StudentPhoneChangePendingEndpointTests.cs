using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using EduPlatform.Api.Identity;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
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

public sealed class StudentPhoneChangePendingEndpointTests
{
    [Theory]
    [InlineData("/api/v1/identity/phone/change/pending")]
    [InlineData("/api/v1/identity/phone/change/pending/{0}")]
    public async Task PendingRequestResponseIncludesInitiatingDeviceContext(string route)
    {
        var accountId = StudentAuthenticationHandler.StudentId;
        var now = DateTimeOffset.UtcNow;
        var request = StudentPhoneChangeRequest.Create(
            accountId, "+989123456789", "+989123456780", Guid.NewGuid(),
            "Android SM-A556E", now, now.AddMinutes(10));
        var repository = new StubPhoneChangeRepository(request);

        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityRateLimitStore, AllowAllRateLimitStore>();
                services.AddSingleton<IStartupFilter, LoopbackAddressStartupFilter>();
                services.AddSingleton<IOptions<IdentityRateLimitOptions>>(
                    Options.Create(new IdentityRateLimitOptions()));
                services.AddSingleton<IStudentPhoneChangeRequestRepository>(repository);
                services.AddScoped(provider => new ChangeStudentPhoneNumberService(
                    null!,
                    provider.GetRequiredService<IStudentPhoneChangeRequestRepository>(),
                    null!,
                    TimeProvider.System));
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
        var path = route.Contains("{0}", StringComparison.Ordinal) ? string.Format(route, request.Id) : route;

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var payload = json.RootElement;
        Assert.Equal("Android SM-A556E", payload.GetProperty("deviceLabel").GetString());
        Assert.Equal("+989******780", payload.GetProperty("newPhoneNumberE164").GetString());
        Assert.Equal(request.Id, payload.GetProperty("id").GetGuid());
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

    private sealed class AllowAllRateLimitStore : IIdentityRateLimitStore
    {
        public Task<bool> TryConsumeAsync(
            IReadOnlyCollection<IdentityRateLimitBucket> buckets,
            CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class StubPhoneChangeRepository(StudentPhoneChangeRequest request)
        : IStudentPhoneChangeRequestRepository
    {
        public Task<bool> CreatePendingAsync(StudentPhoneChangeRequest item, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<StudentPhoneChangeRequest?> GetPendingAsync(Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<StudentPhoneChangeRequest?>(
                request.StudentAccountId == accountId && request.Id == requestId && request.IsPendingAt(now) ? request : null);

        public Task<StudentPhoneChangeRequest?> GetLatestPendingAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<StudentPhoneChangeRequest?>(
                request.StudentAccountId == accountId && request.IsPendingAt(now) ? request : null);

        public Task<bool> CancelPendingAsync(Guid accountId, Guid requestId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> CompleteAsync(
            Guid accountId, Guid requestId, DateTimeOffset changedAt,
            Func<StudentPhoneChangeRequest, CancellationToken, Task<bool>> verifyOwnershipCodes,
            CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class StudentAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "StudentPhoneChangePendingTest";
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
}
