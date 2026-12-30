using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace EduPlatform.Api.Auth;

/// <summary>Issues short-lived signed access tokens with explicit account-type isolation.</summary>
public sealed class AccessTokenIssuer(IConfiguration configuration, TimeProvider timeProvider)
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    public IssuedAccessToken Issue(Guid studentAccountId, Guid sessionId) =>
        IssueForAccount(studentAccountId, sessionId, "student", "Student");

    public IssuedAccessToken IssueTeacher(Guid teacherAccountId, Guid sessionId) =>
        IssueForAccount(teacherAccountId, sessionId, "teacher", "Teacher");

    public IssuedAccessToken IssueAdmin(Guid adminAccountId, Guid sessionId) =>
        IssueForAccount(adminAccountId, sessionId, "admin", "Administrator");

    private IssuedAccessToken IssueForAccount(Guid accountId, Guid sessionId, string accountType, string role)
    {
        if (accountId == Guid.Empty || sessionId == Guid.Empty)
            throw new ArgumentException("Account and session identifiers are required.");

        var signingKey = configuration["Authentication:SigningKey"];
        var issuer = configuration["Authentication:Issuer"];
        var audience = configuration["Authentication:Audience"];

        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32 ||
            string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("Access-token signing configuration is incomplete.");

        var now = timeProvider.GetUtcNow();
        var expiresAt = now + AccessTokenLifetime;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, accountId.ToString()),
            new Claim("sid", sessionId.ToString()),
            new Claim("account_type", accountType),
            new Claim("role", role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        return new IssuedAccessToken(new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);
