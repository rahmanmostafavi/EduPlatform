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

namespace EduPlatform.Api.Tests;

public sealed class TeacherEndpointAuthorizationTests : IClassFixture<TeacherApiFactory>
{
    private readonly TeacherApiFactory _factory;

    public TeacherEndpointAuthorizationTests(TeacherApiFactory factory) => _factory = factory;

    [Fact]
    public async Task StudentAccessTokenCannotUpdateTeacherProfile()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateStudentToken(_factory.TeacherId));

        var response = await client.PutAsJsonAsync("/api/v1/teacher-auth/profile", new
        {
            displayName = "Unauthorized update",
            bio = (string?)null,
            avatarReference = (string?)null,
            isPubliclyVisible = true
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Initial Teacher", _factory.Profile.DisplayName);
        Assert.False(_factory.Profile.IsPubliclyVisible);
    }

    [Fact]
    public async Task TeacherAccessTokenCanUpdateItsOwnProfile()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateTeacherToken());

        var response = await client.PutAsJsonAsync("/api/v1/teacher-auth/profile", new
        {
            displayName = "Updated Teacher",
            bio = "Verified profile",
            avatarReference = (string?)null,
            isPubliclyVisible = true
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Updated Teacher", _factory.Profile.DisplayName);
        Assert.True(_factory.Profile.IsPubliclyVisible);
    }
}

public sealed class TeacherApiFactory : WebApplicationFactory<Program>
{
    private const string SigningKey = "integration-test-signing-key-with-more-than-32-bytes";
    private const string Issuer = "EduPlatform.IntegrationTests";
    private const string Audience = "EduPlatform.Tests";
    private readonly TeacherAccount _account;
    public Guid TeacherId { get; } = Guid.NewGuid();
    public TeacherProfile Profile { get; }

    public TeacherApiFactory()
    {
        _account = TeacherAccount.Create(TeacherId, "+989123456789", DateTimeOffset.UtcNow);
        _account.VerifyPhone();
        Profile = TeacherProfile.Create(TeacherId, "Initial Teacher", DateTimeOffset.UtcNow);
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
                ["Authentication:SigningKey"] = SigningKey,
                ["Authentication:Issuer"] = Issuer,
                ["Authentication:Audience"] = Audience,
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
