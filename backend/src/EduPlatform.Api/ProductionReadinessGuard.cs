using System.Text;
using Microsoft.Extensions.Configuration;

namespace EduPlatform.Api;

/// <summary>Prevents an API instance with development-only identity dependencies from starting in production.</summary>
public static class ProductionReadinessGuard
{
    public static void Validate(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var failures = new List<string>();
        var connectionString = configuration.GetConnectionString("EduPlatform");
        if (string.IsNullOrWhiteSpace(connectionString))
            failures.Add("ConnectionStrings:EduPlatform must be configured.");
        var signingKey = configuration["Authentication:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
            failures.Add("Authentication:SigningKey must contain at least 32 UTF-8 bytes.");
        if (string.IsNullOrWhiteSpace(configuration["Authentication:Issuer"]))
            failures.Add("Authentication:Issuer must be configured.");
        if (string.IsNullOrWhiteSpace(configuration["Authentication:Audience"]))
            failures.Add("Authentication:Audience must be configured.");
        var otpKey = configuration["Identity:Otp:HmacKey"];
        try
        {
            if (string.IsNullOrWhiteSpace(otpKey) || Convert.FromBase64String(otpKey).Length < 32)
                failures.Add("Identity:Otp:HmacKey must be base64-encoded and contain at least 32 random bytes.");
        }
        catch (FormatException)
        {
            failures.Add("Identity:Otp:HmacKey must be valid base64.");
        }
        // A configuration flag is not proof of readiness: the production SMS provider is still missing.
        failures.Add("Distributed SQL-backed OTP production readiness is blocked until a production delivery provider is implemented and registered.");
        if (failures.Count > 0)
            throw new InvalidOperationException("EduPlatform production startup is blocked: " + string.Join(" ", failures));
    }
}
