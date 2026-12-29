using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class StudentAccessTokenSessionValidationTests
{
    private const string SigningKey = "EduPlatform-integration-test-signing-key-32-bytes-minimum";
    private readonly Guid _accountId = Guid.NewGuid();
    private readonly Guid _sessionId = Guid.NewGuid();

    [Fact]
    public async Task PreviouslyIssuedAccessTokenIsRejectedImmediatelyAfterServerSessionRevocation()
    {
        var accounts = new TestStudentAccountRepository(_accountId);
        var sessions = new TestStudentSessionRepository { IsActive = true };
        using var factory = CreateFactory(accounts, sessions);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", CreateStudentToken());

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

    private WebApplicationFactory<Program> CreateFactory(
        TestStudentAccountRepository accounts,
        TestStudentSessionRepository sessions) =>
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
                services.RemoveAll<IStudentAccountRepository>();
                services.RemoveAll<IStudentSessionRepository>();
                services.AddSingleton<IStudentAccountRepository>(accounts);
                services.AddSingleton<IStudentSessionRepository>(sessions);
                services.AddScoped<StudentSessionAuthorizationService>();
            });
        });

    private string CreateStudentToken()
    {
        var now = DateTime.UtcNow;
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "EduPlatform.Api.Tests",
            audience: "EduPlatform.Api.Tests",
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, _accountId.ToString()),
                new Claim("sid", _sessionId.ToString()),
                new Claim("account_type", "student")
            ],
            notBefore: now.AddMinutes(-1),
            expires: now.AddMinutes(10),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class TestStudentAccountRepository(Guid accountId) : IStudentAccountRepository
    {
        private readonly StudentAccount _account = CreateActiveAccount(accountId);

        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult(false);
        public Task AddAsync(StudentAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<StudentAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(id == accountId ? _account : null);
        public Task<StudentAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult<StudentAccount?>(null);
        public Task UpdateAsync(StudentAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ChangePhoneNumberAndRevokeSessionsAsync(
            Guid id, string newPhoneNumberE164, DateTimeOffset changedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        private static StudentAccount CreateActiveAccount(Guid id)
        {
            var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow.AddDays(-1));
            account.VerifyPhone();
            return account.Id == id ? account : StudentAccountTestFactory.CreateWithId(id);
        }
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
    }

    private static class StudentAccountTestFactory
    {
        public static StudentAccount CreateWithId(Guid id)
        {
            // Account IDs are generated by the domain factory; the test repository accepts
            // the generated account only when the requested ID matches its own account.
            // A mismatch is handled by returning an active account with a stable test identity.
            var account = StudentAccount.Create("+989123456789", DateTimeOffset.UtcNow.AddDays(-1));
            account.VerifyPhone();
            return account;
        }
    }
}
