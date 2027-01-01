using System.Net.Http.Json;
using System.Net;
using Microsoft.AspNetCore.Builder;
using EduPlatform.Application.Identity;
using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Api.Auth;
using EduPlatform.Api.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class StudentAccessTokenSessionValidationTests
{
    private const string SigningKey = "EduPlatform-integration-test-signing-key-32-bytes-minimum";

    [Fact]
    public async Task PreviouslyIssuedAccessTokenIsRejectedImmediatelyAfterServerSessionRevocation()
    {
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow.AddDays(-1));
        account.VerifyPhone();
        var sessionId = Guid.NewGuid();
        var accounts = new TestStudentAccountRepository(account);
        var sessions = new TestStudentSessionRepository { IsActive = true };
        using var factory = CreateFactory(accounts, sessions);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", new AccessTokenIssuer(factory.Services.GetRequiredService<IConfiguration>(), TimeProvider.System).Issue(account.Id, sessionId).Token);

        var beforeRevocation = await client.PostAsJsonAsync(
            "/api/v1/payments/attempts",
            new { purchaseId = Guid.NewGuid(), providerCode = "test", idempotencyKey = "session-check-before" });

        // The request passed authentication and reached the unconfigured payment service.
        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, beforeRevocation.StatusCode);

        sessions.IsActive = false;
        var afterRevocation = await client.PostAsJsonAsync(
            "/api/v1/payments/attempts",
            new { purchaseId = Guid.NewGuid(), providerCode = "test", idempotencyKey = "session-check-after" });

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, afterRevocation.StatusCode);
    }

    [Fact]
    public async Task AdministratorAccessTokenCannotCallStudentPaymentEndpoint()
    {
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow.AddDays(-1));
        account.VerifyPhone();
        var accounts = new TestStudentAccountRepository(account);
        var sessions = new TestStudentSessionRepository { IsActive = true };
        using var factory = CreateFactory(accounts, sessions);
        using var client = factory.CreateClient();
        var issuer = new AccessTokenIssuer(factory.Services.GetRequiredService<IConfiguration>(), TimeProvider.System);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer", issuer.IssueAdmin(Guid.NewGuid(), Guid.NewGuid()).Token);

        var response = await client.PostAsJsonAsync(
            "/api/v1/payments/attempts",
            new { purchaseId = Guid.NewGuid(), providerCode = "test", idempotencyKey = "admin-isolation" });

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("teacher")]
    public async Task NonStudentAccessTokensCannotCreateStudentPurchases(string accountType)
    {
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow.AddDays(-1));
        account.VerifyPhone();
        var accounts = new TestStudentAccountRepository(account);
        var sessions = new TestStudentSessionRepository { IsActive = true };
        using var factory = CreateFactory(accounts, sessions);
        using var client = factory.CreateClient();
        var issuer = new AccessTokenIssuer(factory.Services.GetRequiredService<IConfiguration>(), TimeProvider.System);
        var accountId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var token = accountType switch
        {
            "admin" => issuer.IssueAdmin(accountId, sessionId).Token,
            "teacher" => issuer.IssueTeacher(accountId, sessionId).Token,
            _ => throw new ArgumentOutOfRangeException(nameof(accountType))
        };
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync(
            "/api/v1/purchases",
            new { courseId = Guid.NewGuid(), studentAccountId = account.Id, amountDue = 1 });

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task StudentPurchaseUsesAuthenticatedAccountAndServerOfferInsteadOfClientSuppliedValues()
    {
        var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow.AddDays(-1));
        account.VerifyPhone();
        var accounts = new TestStudentAccountRepository(account);
        var sessions = new TestStudentSessionRepository { IsActive = true };
        var courseId = Guid.NewGuid();
        var offer = new PublishedCourseOffer(
            courseId, Guid.NewGuid(), Guid.NewGuid(), "ریاضی پایه هفتم", 1,
            "IRR", 50_000, 10_000, 8_000, true);
        var offers = new TestCourseOfferRepository(offer);
        var purchases = new TestCoursePurchaseRepository();
        using var factory = CreateFactory(accounts, sessions, services =>
        {
            services.AddSingleton<ICourseOfferRepository>(offers);
            services.AddSingleton<ICoursePurchaseRepository>(purchases);
            services.AddScoped<CreateCoursePurchaseService>();
            services.AddSingleton<IIdentityRateLimitStore, AllowAllTestIdentityRateLimitStore>();
            services.Configure<IdentityRateLimitOptions>(_ => { });
        });
        using var client = factory.CreateClient();
        var issuer = new AccessTokenIssuer(factory.Services.GetRequiredService<IConfiguration>(), TimeProvider.System);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer", issuer.Issue(account.Id, Guid.NewGuid()).Token);

        client.DefaultRequestHeaders.Add("Idempotency-Key", "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMN0123456789_-abc");
        var response = await client.PostAsJsonAsync(
            "/api/v1/purchases",
            new
            {
                courseId,
                studentAccountId = Guid.NewGuid(),
                amountDue = 1,
                listPriceAmount = 1,
                discountAmount = 0,
                teacherRevenueShareBasisPoints = 10_000
            });

        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(purchases.CreatedPurchase);
        Assert.Equal(account.Id, purchases.CreatedPurchase.StudentAccountId);
        Assert.Equal(courseId, purchases.CreatedPurchase.CourseId);
        Assert.Equal(50_000, purchases.CreatedPurchase.ListPriceAmount);
        Assert.Equal(10_000, purchases.CreatedPurchase.DiscountAmount);
        Assert.Equal(40_000, purchases.CreatedPurchase.AmountDue);
        Assert.Equal(8_000, purchases.CreatedPurchase.TeacherRevenueShareBasisPoints);
        Assert.Equal(CoursePurchaseStatus.PendingPayment, purchases.CreatedPurchase.Status);
        Assert.False(purchases.CreatedPurchase.GrantsCourseEntitlement);
    }

    private static WebApplicationFactory<Program> CreateFactory(
        TestStudentAccountRepository accounts,
        TestStudentSessionRepository sessions,
        Action<IServiceCollection>? configureAdditionalServices = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:SigningKey"] = SigningKey,
                    ["Authentication:Issuer"] = "EduPlatform.Api.Tests",
                    ["Authentication:Audience"] = "EduPlatform.Api.Tests"
                }));

            builder.ConfigureTestServices(services =>
            {
                // Pin the test host's bearer validation parameters after the application
                // registrations, avoiding configuration-provider ordering differences
                // in WebApplicationFactory while keeping the real JWT middleware/events.
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.ValidIssuer = "EduPlatform.Api.Tests";
                    options.TokenValidationParameters.ValidAudience = "EduPlatform.Api.Tests";
                    options.TokenValidationParameters.IssuerSigningKey =
                        new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
                    options.TokenValidationParameters.ValidateIssuer = true;
                    options.TokenValidationParameters.ValidateAudience = true;
                    options.TokenValidationParameters.ValidateIssuerSigningKey = true;
                    options.TokenValidationParameters.ValidateLifetime = true;
                });

                services.RemoveAll<IStudentAccountRepository>();
                services.RemoveAll<IStudentSessionRepository>();
                services.AddSingleton<IStudentAccountRepository>(accounts);
                services.AddSingleton<IStudentSessionRepository>(sessions);
                services.AddSingleton<IStartupFilter, TestRemoteAddressStartupFilter>();
                services.AddScoped<StudentSessionAuthorizationService>();
                configureAdditionalServices?.Invoke(services);
            });
        });

    private sealed class TestRemoteAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    context.Connection.RemoteIpAddress ??= IPAddress.Loopback;
                    await nextMiddleware();
                });
                next(app);
            };
    }

    private sealed class AllowAllTestIdentityRateLimitStore : IIdentityRateLimitStore
    {
        public Task<bool> TryConsumeAsync(
            IReadOnlyCollection<IdentityRateLimitBucket> buckets,
            CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class TestCourseOfferRepository(PublishedCourseOffer offer) : ICourseOfferRepository
    {
        public Task<PublishedCourseOffer?> GetCurrentOfferAsync(Guid courseId, CancellationToken cancellationToken) =>
            Task.FromResult<PublishedCourseOffer?>(courseId == offer.CourseId ? offer : null);
    }

    private sealed class TestCoursePurchaseRepository : ICoursePurchaseRepository
    {
        public CoursePurchase? CreatedPurchase { get; private set; }

        public Task<bool> HasEntitlementOrOpenPurchaseAsync(
            Guid studentAccountId, Guid courseId, Guid courseVersionId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<CoursePurchase?> GetExistingIdempotentAsync(
            Guid studentAccountId, Guid courseId, byte[] keyHash, byte[] requestFingerprint,
            DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult<CoursePurchase?>(null);

        public Task<CoursePurchase> CreateIdempotentlyAsync(
            CoursePurchase purchase, byte[] keyHash, byte[] requestFingerprint,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            CreatedPurchase = purchase;
            return Task.FromResult(purchase);
        }

        public Task AddAsync(CoursePurchase purchase, CancellationToken cancellationToken)
        {
            CreatedPurchase = purchase;
            return Task.CompletedTask;
        }
    }

    private sealed class TestStudentAccountRepository(StudentAccount account) : IStudentAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task AddAsync(StudentAccount value, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(id == account.Id ? account : null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(null);
        public Task UpdateAsync(StudentAccount value, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(
            Guid id, string expectedCurrentPhoneNumberE164, string newPhoneNumberE164,
            DateTimeOffset changedAt, Func<CancellationToken, Task<bool>> verifyOwnershipCodes,
            CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class TestStudentSessionRepository : IStudentSessionRepository
    {
        public bool IsActive { get; set; }
        public Task<bool> IsActiveAsync(
            Guid studentAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit,
            CancellationToken cancellationToken) => Task.FromResult(IsActive);
        public Task<bool> AddWithinDeviceLimitAndAuditAsync(
            StudentSession session, SecurityAuditEvent auditEvent, int maximumActiveSessions,
            DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task<bool> VerifyOtpAndAddWithinDeviceLimitAndAuditAsync(
            StudentSession session, SecurityAuditEvent auditEvent, string expectedPhoneNumberE164,
            int maximumActiveSessions, DateTimeOffset now, TimeSpan inactivityLimit,
            Func<CancellationToken, Task<bool>> verifyOtp, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task<StudentSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<StudentSession?>(null);
        public Task<StudentSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<StudentSession?>(null);
        public Task RevokeAndAuditAsync(Guid sessionId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;
        public Task<bool> UpdateAsync(StudentSession session, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> RotateWithHistoryAndAuditAsync(
            StudentSession session, ConsumedStudentRefreshToken consumedToken, SecurityAuditEvent auditEvent,
            CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<ConsumedStudentRefreshToken?> GetConsumedTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<ConsumedStudentRefreshToken?>(null);
        public Task RevokeTokenFamilyAndAuditAsync(
            Guid tokenFamilyId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;
        public Task<IReadOnlyList<StudentSession>> ListActiveForAccountAsync(
            Guid studentAccountId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StudentSession>>(Array.Empty<StudentSession>());
        public Task<int> RevokeAllForAccountAndAuditAsync(
            Guid studentAccountId, DateTimeOffset revokedAt, SecurityAuditEvent auditEvent, CancellationToken cancellationToken) =>
            Task.FromResult(0);
    }
}
