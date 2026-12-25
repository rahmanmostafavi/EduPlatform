using EduPlatform.Api.Auth;
using Microsoft.Extensions.Configuration;
using System.IdentityModel.Tokens.Jwt;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class AccessTokenIssuerTests
{
    [Fact]
    public void IssueCreatesHs256TokenWithFifteenMinuteLifetimeAndSessionClaims()
    {
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var accountId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = "a-test-signing-key-with-at-least-32-bytes",
                ["Authentication:Issuer"] = "EduPlatform.Tests",
                ["Authentication:Audience"] = "EduPlatform.Student"
            })
            .Build();

        var issued = new AccessTokenIssuer(configuration, new FixedTimeProvider(now))
            .Issue(accountId, sessionId);
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(issued.Token);

        Assert.Equal("HS256", parsed.Header.Alg);
        Assert.Equal("EduPlatform.Tests", parsed.Issuer);
        Assert.Contains("EduPlatform.Student", parsed.Audiences);
        Assert.Equal(accountId.ToString(), parsed.Subject);
        Assert.Equal(sessionId.ToString(), parsed.Claims.Single(x => x.Type == "sid").Value);
        Assert.Equal(now.AddMinutes(15), issued.ExpiresAt);
        Assert.Equal(now.AddMinutes(15).UtcDateTime, parsed.ValidTo);
    }

    [Fact]
    public void IssueTeacherCreatesTokenWithTeacherAccountTypeAndRole()
    {
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var accountId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = "a-test-signing-key-with-at-least-32-bytes",
                ["Authentication:Issuer"] = "EduPlatform.Tests",
                ["Authentication:Audience"] = "EduPlatform.Student"
            })
            .Build();

        var issued = new AccessTokenIssuer(configuration, new FixedTimeProvider(now))
            .IssueTeacher(accountId, sessionId);
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(issued.Token);

        Assert.Equal(accountId.ToString(), parsed.Subject);
        Assert.Equal(sessionId.ToString(), parsed.Claims.Single(x => x.Type == "sid").Value);
        Assert.Equal("teacher", parsed.Claims.Single(x => x.Type == "account_type").Value);
        Assert.Equal("Teacher", parsed.Claims.Single(x => x.Type == System.Security.Claims.ClaimTypes.Role).Value);
    }

    [Fact]
    public void IssueStudentMarksTokenAsStudent()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = "a-test-signing-key-with-at-least-32-bytes",
                ["Authentication:Issuer"] = "EduPlatform.Tests",
                ["Authentication:Audience"] = "EduPlatform.Student"
            })
            .Build();

        var issued = new AccessTokenIssuer(configuration, new FixedTimeProvider(DateTimeOffset.UtcNow))
            .Issue(Guid.NewGuid(), Guid.NewGuid());
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(issued.Token);

        Assert.Equal("student", parsed.Claims.Single(x => x.Type == "account_type").Value);
        Assert.Equal("Student", parsed.Claims.Single(x => x.Type == System.Security.Claims.ClaimTypes.Role).Value);
    }

    [Fact]
    public void IssueRejectsMissingOrWeakSigningConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        var issuer = new AccessTokenIssuer(configuration, new FixedTimeProvider(DateTimeOffset.UtcNow));

        Assert.Throws<InvalidOperationException>(() => issuer.Issue(Guid.NewGuid(), Guid.NewGuid()));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
