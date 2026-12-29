using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EduPlatform.Api.Auth;
using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class TeacherEndpointAuthorizationTests
{

    [Fact]
    public async Task StudentAccessTokenCannotUpdateTeacherProfile()
    {
        using var factory = new TeacherApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateStudentToken(factory.TeacherId));

        var response = await client.PutAsJsonAsync("/api/v1/teacher-auth/profile", new
        {
            displayName = "Unauthorized update",
            bio = (string?)null,
            avatarReference = (string?)null,
            isPubliclyVisible = true
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Initial Teacher", factory.Profile.DisplayName);
        Assert.False(factory.Profile.IsPubliclyVisible);
    }

    [Fact]
    public async Task AdministratorIdentityEndpointsFailClosedWhenSigningExistsButPersistenceIsMissing()
    {
        using var factory = new TeacherApiFactory();
        using var client = factory.CreateClient();

        var signIn = await client.PostAsJsonAsync(
            "/api/v1/admin-auth/sign-in",
            new { username = "admin", password = "invalid", totpCode = "000000", deviceLabel = "test" });
        var recoverySignIn = await client.PostAsJsonAsync(
            "/api/v1/admin-auth/sign-in/recovery",
            new { username = "admin", password = "invalid", recoveryCode = "invalid", deviceLabel = "test" });
        var refresh = await client.PostAsJsonAsync(
            "/api/v1/admin-auth/session/refresh",
            new { refreshToken = "invalid" });
        var logout = await client.PostAsJsonAsync(
            "/api/v1/admin-auth/session/logout",
            new { refreshToken = "invalid" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, signIn.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, recoverySignIn.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, logout.StatusCode);
    }

    [Fact]
    public async Task ProtectedTeacherEndpointRejectsRequestsWhenSigningIsNotConfigured()
    {
        using var factory = new TeacherApiFactory(configureSigning: false);
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/v1/teacher-auth/profile", new
        {
            displayName = "Must not be applied",
            bio = (string?)null,
            avatarReference = (string?)null,
            isPubliclyVisible = true
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Initial Teacher", factory.Profile.DisplayName);
        Assert.False(factory.Profile.IsPubliclyVisible);
    }

    [Fact]
    public async Task TeacherAccessTokenCanUpdateItsOwnProfile()
    {
        using var factory = new TeacherApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateTeacherToken());

        var response = await client.PutAsJsonAsync("/api/v1/teacher-auth/profile", new
        {
            displayName = "Updated Teacher",
            bio = "Verified profile",
            avatarReference = (string?)null,
            isPubliclyVisible = true
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Updated Teacher", factory.Profile.DisplayName);
        Assert.True(factory.Profile.IsPubliclyVisible);
    }
}

public sealed class TeacherApiFactory : WebApplicationFactory<Program>
{
    private const string SigningKey = "integration-test-signing-key-with-more-than-32-bytes";
    private const string Issuer = "EduPlatform.IntegrationTests";
    private const string Audience = "EduPlatform.Tests";
    private readonly TeacherAccount _account;
    private readonly bool _configureSigning;
    public Guid TeacherId { get; } = Guid.NewGuid();
    public TeacherProfile Profile { get; }

    private readonly string? _previousSigningKey = Environment.GetEnvironmentVariable("Authentication__SigningKey");
    private readonly string? _previousIssuer = Environment.GetEnvironmentVariable("Authentication__Issuer");
    private readonly string? _previousAudience = Environment.GetEnvironmentVariable("Authentication__Audience");
    private readonly string? _previousConnectionString = Environment.GetEnvironmentVariable("ConnectionStrings__EduPlatform");

    public TeacherApiFactory(bool configureSigning = true)
    {
        _configureSigning = configureSigning;
        // Program reads configuration while constructing the host; set environment values
        // before WebApplicationFactory starts that host.
        Environment.SetEnvironmentVariable("Authentication__SigningKey", configureSigning ? SigningKey : null);
        Environment.SetEnvironmentVariable("Authentication__Issuer", configureSigning ? Issuer : null);
        Environment.SetEnvironmentVariable("Authentication__Audience", configureSigning ? Audience : null);
        Environment.SetEnvironmentVariable("ConnectionStrings__EduPlatform", "");

        _account = TeacherAccount.Create(TeacherId, "+989123456789", DateTimeOffset.UtcNow);
        _account.VerifyPhone();
        Profile = TeacherProfile.Create(TeacherId, "Initial Teacher", DateTimeOffset.UtcNow);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        Environment.SetEnvironmentVariable("Authentication__SigningKey", _previousSigningKey);
        Environment.SetEnvironmentVariable("Authentication__Issuer", _previousIssuer);
        Environment.SetEnvironmentVariable("Authentication__Audience", _previousAudience);
        Environment.SetEnvironmentVariable("ConnectionStrings__EduPlatform", _previousConnectionString);
    }

    public string CreateStudentToken(Guid subject) =>
        CreateIssuer().Issue(subject, Guid.NewGuid()).Token;

    public string CreateTeacherToken() =>
        CreateIssuer().IssueTeacher(TeacherId, Guid.NewGuid()).Token;

    private AccessTokenIssuer CreateIssuer()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = SigningKey,
                ["Authentication:Issuer"] = Issuer,
                ["Authentication:Audience"] = Audience
            })
            .Build();
        return new AccessTokenIssuer(configuration, TimeProvider.System);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = _configureSigning ? SigningKey : null,
                ["Authentication:Issuer"] = _configureSigning ? Issuer : null,
                ["Authentication:Audience"] = _configureSigning ? Audience : null,
                ["ConnectionStrings:EduPlatform"] = ""
            }));

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ITeacherAccountRepository>(new FakeTeacherAccounts(_account));
            services.AddSingleton<ITeacherProfileManagementRepository>(new FakeTeacherProfiles(Profile));
            services.AddScoped<UpdateTeacherProfileService>();
        });
    }

    private sealed class FakeTeacherAccounts(TeacherAccount account) : ITeacherAccountRepository
    {
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task AddAsync(TeacherAccount account, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<TeacherAccount?> GetByIdAsync(Guid teacherProfileId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherAccount?>(account.Id == teacherProfileId ? account : null);
        public Task<TeacherAccount?> GetByPhoneNumberAsync(string phoneNumberE164, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherAccount?>(account.PhoneNumberE164 == phoneNumberE164 ? account : null);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeTeacherProfiles(TeacherProfile profile) : ITeacherProfileManagementRepository
    {
        public Task<TeacherProfile?> GetByIdAsync(Guid teacherId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherProfile?>(profile.Id == teacherId ? profile : null);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
