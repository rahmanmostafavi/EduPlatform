using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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

        ValidateBase64Secret(configuration, "Identity:Otp:HmacKey", 32, null, failures);
        ValidateBase64Secret(configuration, "IdentityRateLimiting:HmacKey", 32, null, failures);
        ValidateOptionalPreviousRateLimitKey(configuration, failures);
        ValidateBase64Secret(configuration, "AdminSecurity:TotpEncryptionKey", 32, 32, failures);
        ValidateKeyRing(configuration, "AdminSecurity:MfaRecoveryResultEncryption", failures);
        ValidateKeyRing(configuration, "StudentSecurity:RefreshRecovery", failures);

        // A configuration flag is not proof of readiness: the production SMS provider is still missing.
        failures.Add("Distributed SQL-backed OTP production readiness is blocked until a production delivery provider is implemented and registered.");
        if (failures.Count > 0)
            throw new InvalidOperationException("EduPlatform production startup is blocked: " + string.Join(" ", failures));
    }

    private static void ValidateOptionalPreviousRateLimitKey(IConfiguration configuration, ICollection<string> failures)
    {
        var previous = configuration["IdentityRateLimiting:PreviousHmacKey"];
        if (string.IsNullOrWhiteSpace(previous))
            return;

        var currentBytes = DecodeSecret(configuration["IdentityRateLimiting:HmacKey"]);
        var previousBytes = DecodeSecret(previous);
        if (previousBytes is null || previousBytes.Length < 32)
        {
            failures.Add("IdentityRateLimiting:PreviousHmacKey must be base64-encoded and contain at least 32 bytes.");
        }
        else if (currentBytes is not null && CryptographicOperations.FixedTimeEquals(currentBytes, previousBytes))
        {
            failures.Add("IdentityRateLimiting:PreviousHmacKey must differ from IdentityRateLimiting:HmacKey.");
        }

        if (currentBytes is not null) CryptographicOperations.ZeroMemory(currentBytes);
        if (previousBytes is not null) CryptographicOperations.ZeroMemory(previousBytes);
    }

    private static void ValidateKeyRing(IConfiguration configuration, string sectionPath, ICollection<string> failures)
    {
        var activeKeyId = configuration[$"{sectionPath}:ActiveKeyId"];
        if (string.IsNullOrWhiteSpace(activeKeyId) ||
            !Regex.IsMatch(activeKeyId, @"\A[A-Za-z0-9._-]{1,100}\z", RegexOptions.CultureInvariant))
        {
            failures.Add($"{sectionPath}:ActiveKeyId must contain a valid key identifier.");
            return;
        }

        var keySection = configuration.GetSection($"{sectionPath}:Keys");
        var activeKey = keySection[activeKeyId];
        var activeKeyBytes = DecodeSecret(activeKey);
        if (activeKeyBytes is null || activeKeyBytes.Length != 32)
        {
            failures.Add($"{sectionPath}:Keys:{activeKeyId} must be base64-encoded and contain exactly 32 bytes.");
        }
        if (activeKeyBytes is not null)
            CryptographicOperations.ZeroMemory(activeKeyBytes);

        foreach (var child in keySection.GetChildren())
        {
            if (!Regex.IsMatch(child.Key, @"\A[A-Za-z0-9._-]{1,100}\z", RegexOptions.CultureInvariant))
            {
                failures.Add($"{sectionPath}:Keys contains an invalid key identifier.");
                continue;
            }

            var keyBytes = DecodeSecret(child.Value);
            if (keyBytes is null || keyBytes.Length != 32)
                failures.Add($"{sectionPath}:Keys:{child.Key} must be base64-encoded and contain exactly 32 bytes.");
            if (keyBytes is not null) CryptographicOperations.ZeroMemory(keyBytes);
        }
    }

    private static void ValidateBase64Secret(
        IConfiguration configuration, string path, int minimumBytes, int? maximumBytes, ICollection<string> failures)
    {
        var bytes = DecodeSecret(configuration[path]);
        if (bytes is null || bytes.Length < minimumBytes || (maximumBytes is not null && bytes.Length > maximumBytes))
        {
            var size = maximumBytes == minimumBytes
                ? $"exactly {minimumBytes} bytes"
                : $"at least {minimumBytes} bytes";
            failures.Add($"{path} must be base64-encoded and contain {size}.");
        }
        if (bytes is not null) CryptographicOperations.ZeroMemory(bytes);
    }

    private static byte[]? DecodeSecret(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded)) return null;
        try { return Convert.FromBase64String(encoded); }
        catch (FormatException) { return null; }
    }
}
