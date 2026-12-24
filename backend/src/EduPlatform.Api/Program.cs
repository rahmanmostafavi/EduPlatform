var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapGet("/api/v1/health", () => Results.Ok(new
{
    status = "healthy",
    service = "EduPlatform.Api",
    version = "0.1.0"
})).WithName("GetHealth");

app.MapHealthChecks("/health");

app.Run();

public partial class Program { }
