using System.Threading.RateLimiting;
using EduPlatform.Api.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using EduPlatform.Api.Identity;
using EduPlatform.Api.Catalog;
using EduPlatform.Api.Payments;
using EduPlatform.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddAuthorization();
builder.Services.AddSingleton(TimeProvider.System);

var signingKey = builder.Configuration["Authentication:SigningKey"];
var tokenIssuer = builder.Configuration["Authentication:Issuer"];
var tokenAudience = builder.Configuration["Authentication:Audience"];
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme);
if (!string.IsNullOrWhiteSpace(signingKey))
{
    if (Encoding.UTF8.GetByteCount(signingKey) < 32 ||
        string.IsNullOrWhiteSpace(tokenIssuer) ||
        string.IsNullOrWhiteSpace(tokenAudience))
    {
        throw new InvalidOperationException("Authentication signing key (>=32 bytes), issuer, and audience must all be configured.");
    }

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
    builder.Services.AddScoped<AccessTokenIssuer>();
    builder.Services.AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = tokenIssuer,
                ValidateAudience = true,
                ValidAudience = tokenAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = key,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            };
        });
}
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("identity-otp", context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 4,
            Window = TimeSpan.FromMinutes(1),
            AutoReplenishment = true,
            QueueLimit = 0
        }));
});

var sqlServerConnectionString = builder.Configuration.GetConnectionString("EduPlatform");
if (!string.IsNullOrWhiteSpace(sqlServerConnectionString))
{
    builder.Services.AddEduPlatformInfrastructure(sqlServerConnectionString);
}

var app = builder.Build();

app.UseRouting();
app.UseRateLimiter();
// Always enforce authorization metadata. If signing is not configured, the default
// bearer handler is unavailable and protected endpoints fail closed instead of running
// without authorization middleware.
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/v1/health", () => Results.Ok(new
{
    status = "healthy",
    service = "EduPlatform.Api",
    version = "0.1.0"
})).WithName("GetHealth");

app.MapHealthChecks("/health");
app.MapIdentityEndpoints();
app.MapTeacherIdentityEndpoints();
app.MapCatalogEndpoints();
app.MapPaymentEndpoints();

app.Run();

public partial class Program { }
