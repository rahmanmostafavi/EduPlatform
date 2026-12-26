using EduPlatform.Application.Identity;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("EduPlatform")
    ?? builder.Configuration["EDUPLATFORM_CONNECTION_STRING"];
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Set ConnectionStrings__EduPlatform or EDUPLATFORM_CONNECTION_STRING.");

builder.Services.AddDbContext<EduPlatformDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IAdminAccountRepository, AdminAccountRepository>();
builder.Services.AddScoped<IAdminIdentityTransaction, AdminIdentityTransaction>();
builder.Services.AddScoped<IAdminRecoveryCodeRepository, AdminRecoveryCodeRepository>();
builder.Services.AddScoped<IAdminSessionRepository, AdminSessionRepository>();
builder.Services.AddScoped<IAdminAuthorizationRepository, AdminAuthorizationRepository>();
builder.Services.AddScoped<ISecurityAuditRepository, SecurityAuditRepository>();
builder.Services.AddSingleton<IAdminPasswordHasher, AdminPasswordHasher>();
builder.Services.AddSingleton<IAdminTotpService, AdminTotpService>();
builder.Services.AddSingleton<IAdminRecoveryCodeGenerator, AdminRecoveryCodeGenerator>();
builder.Services.AddScoped<AdminBootstrapService>();
builder.Services.AddScoped<AdminMfaEnrollmentService>();

using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
var services = scope.ServiceProvider;
var password = builder.Configuration["EDUPLATFORM_ADMIN_PASSWORD"];
if (string.IsNullOrEmpty(password))
{
    Console.Write("Enter the initial administrator password (minimum 16 characters): ");
    password = ReadSecret();
}
if (password.Length < 16)
    throw new InvalidOperationException("Administrator password must contain at least 16 characters.");

var bootstrap = services.GetRequiredService<AdminBootstrapService>();
var adminId = await bootstrap.CreateInitialAdminAsync("admin", password, CancellationToken.None);
password = string.Empty;

var now = TimeProvider.System.GetUtcNow();
var assigned = await services.GetRequiredService<IAdminIdentityTransaction>().ExecuteAsync(
    async ct =>
    {
        var created = await services.GetRequiredService<IAdminAuthorizationRepository>()
            .AssignInitialSuperAdminAsync(adminId, now, ct);
        if (created)
            await services.GetRequiredService<ISecurityAuditRepository>().AppendAsync(
                SecurityAuditEvent.Create(now, "admin.role.assigned", adminId, null, "success", "bootstrap"), ct);
        return created;
    },
    _ => true,
    CancellationToken.None);

var enrollmentService = services.GetRequiredService<AdminMfaEnrollmentService>();
var enrollment = await enrollmentService.BeginAsync(adminId, "EduPlatform", CancellationToken.None);

Console.WriteLine();
Console.WriteLine("Add this secret manually in Google Authenticator:");
Console.WriteLine(enrollment.Secret);
Console.WriteLine();
Console.WriteLine("Provisioning URI (keep private):");
Console.WriteLine(enrollment.ProvisioningUri);
Console.WriteLine();
Console.Write("Enter the current six-digit code from Google Authenticator: ");
var verificationCode = Console.ReadLine()?.Trim() ?? string.Empty;

var recoveryCodes = await enrollmentService.ConfirmAsync(adminId, verificationCode, CancellationToken.None);

Console.WriteLine();
Console.WriteLine("MFA enabled. Save these 10 recovery codes securely; they are shown only once:");
foreach (var recoveryCode in recoveryCodes)
    Console.WriteLine(recoveryCode);
Console.WriteLine();
Console.WriteLine($"Initial administrator bootstrap completed. Administrator ID: {adminId}");
Console.WriteLine("The initial administrator was assigned the built-in SuperAdmin role.");
Console.WriteLine("Do not save this terminal output in logs or source control.");

static string ReadSecret()
{
    var value = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return value.ToString();
        }
        if (key.Key == ConsoleKey.Backspace)
        {
            if (value.Length > 0) value.Length--;
            continue;
        }
        if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
    }
}
