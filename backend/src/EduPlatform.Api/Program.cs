using EduPlatform.Api.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Security.Cryptography;
using EduPlatform.Api.Identity;
using EduPlatform.Api.Catalog;
using EduPlatform.Api.Payments;
using EduPlatform.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using EduPlatform.Api.Network;

var builder = WebApplication.CreateBuilder(args);

var hasTrustedProxies = TrustedProxyConfiguration.Configure(
    new ForwardedHeadersOptions(), builder.Configuration);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
    TrustedProxyConfiguration.Configure(options, builder.Configuration));

builder.Services.AddOptions<IdentityRateLimitOptions>()
    .Bind(builder.Configuration.GetSection("IdentityRateLimiting:Limits"))
    .Validate(options => options.IsValid, "Identity rate-limit policy values are outside their allowed bounds.")
    .ValidateOnStart();

builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, AdminPermissionPolicyProvider>();
builder.Services.AddAuthorization();
builder.Services.AddSingleton(TimeProvider.System);

var signingKey = builder.Configuration["Authentication:SigningKey"];
var tokenIssuer = builder.Configuration["Authentication:Issuer"];
var tokenAudience = builder.Configuration["Authentication:Audience"];
var hasSigningConfiguration = !string.IsNullOrWhiteSpace(signingKey);
if (hasSigningConfiguration &&
    (Encoding.UTF8.GetByteCount(signingKey!) < 32 ||
     string.IsNullOrWhiteSpace(tokenIssuer) ||
     string.IsNullOrWhiteSpace(tokenAudience)))
{
    throw new InvalidOperationException("Authentication signing key (>=32 bytes), issuer, and audience must all be configured.");
}

var effectiveSigningKey = hasSigningConfiguration
    ? signingKey!
    : Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
var effectiveIssuer = hasSigningConfiguration ? tokenIssuer! : "EduPlatform.Unconfigured";
var effectiveAudience = hasSigningConfiguration ? tokenAudience! : "EduPlatform.Unconfigured";
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(effectiveSigningKey));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = effectiveIssuer,
            ValidateAudience = true,
            ValidAudience = effectiveAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = key,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

if (hasSigningConfiguration)
{
    builder.Services.AddScoped<AccessTokenIssuer>();
}
var sqlServerConnectionString = builder.Configuration.GetConnectionString("EduPlatform");
if (!string.IsNullOrWhiteSpace(sqlServerConnectionString))
{
    builder.Services.AddEduPlatformInfrastructure(sqlServerConnectionString);
    builder.Services.AddScoped<IAuthorizationHandler, AdminPermissionAuthorizationHandler>();
}

var app = builder.Build();

if (hasTrustedProxies)
    app.UseForwardedHeaders();

app.UseRouting();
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
app.MapAdminIdentityEndpoints();
app.MapCatalogEndpoints();
app.MapPaymentEndpoints();

app.Run();

public partial class Program { }
