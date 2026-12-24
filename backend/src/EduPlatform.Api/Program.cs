using System.Threading.RateLimiting;
using EduPlatform.Api.Identity;
using EduPlatform.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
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

app.MapGet("/api/v1/health", () => Results.Ok(new
{
    status = "healthy",
    service = "EduPlatform.Api",
    version = "0.1.0"
})).WithName("GetHealth");

app.MapHealthChecks("/health");
app.MapIdentityEndpoints();

app.Run();

public partial class Program { }
