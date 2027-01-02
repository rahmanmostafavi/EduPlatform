using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class ProductionReadinessGuardTests
{
    [Fact]
    public void ProductionStartupIsBlockedWhenRequiredConfigurationIsMissing()
    {
        var configuration = new ConfigurationBuilder().Build();
        var exception = Assert.Throws<InvalidOperationException>(() => ProductionReadinessGuard.Validate(configuration));
        Assert.Contains("ConnectionStrings:EduPlatform", exception.Message);
        Assert.Contains("Authentication:SigningKey", exception.Message);
        Assert.Contains("Authentication:Issuer", exception.Message);
        Assert.Contains("Authentication:Audience", exception.Message);
        Assert.Contains("Identity:Otp:HmacKey", exception.Message);
        Assert.Contains("IdentityRateLimiting:HmacKey", exception.Message);
        Assert.Contains("AdminSecurity:TotpEncryptionKey", exception.Message);
        Assert.Contains("AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId", exception.Message);
        Assert.Contains("StudentSecurity:RefreshRecovery:ActiveKeyId", exception.Message);
        Assert.Contains("Distributed SQL-backed OTP", exception.Message);
    }

    [Fact]
    public void ProductionStartupRemainsBlockedUntilSmsProviderIsProductionReadyWhenAllSecretsAreValid()
    {
        var key = Convert.ToBase64String(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:EduPlatform"] = "Server=localhost;Database=EduPlatform;Integrated Security=true;TrustServerCertificate=true",
            ["Authentication:SigningKey"] = new string('k', 32),
            ["Authentication:Issuer"] = "https://api.eduplatform.example",
            ["Authentication:Audience"] = "eduplatform-student",
            ["Identity:Otp:HmacKey"] = key,
            ["IdentityRateLimiting:HmacKey"] = key,
            ["AdminSecurity:TotpEncryptionKey"] = key,
            ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = "admin-v1",
            ["AdminSecurity:MfaRecoveryResultEncryption:Keys:admin-v1"] = key,
            ["StudentSecurity:RefreshRecovery:ActiveKeyId"] = "student-v1",
            ["StudentSecurity:RefreshRecovery:Keys:student-v1"] = key
        }).Build();

        var exception = Assert.Throws<InvalidOperationException>(() => ProductionReadinessGuard.Validate(configuration));
        Assert.Contains("Distributed SQL-backed OTP", exception.Message);
        Assert.Contains("production delivery provider", exception.Message);
        Assert.DoesNotContain("must be configured", exception.Message);
        Assert.DoesNotContain("must be base64-encoded", exception.Message);
    }

    [Fact]
    public void ProductionStartupRejectsMalformedOrMissingRecoveryKeys()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:EduPlatform"] = "Server=localhost;Database=EduPlatform;Integrated Security=true",
            ["Authentication:SigningKey"] = new string('k', 32),
            ["Authentication:Issuer"] = "https://api.eduplatform.example",
            ["Authentication:Audience"] = "eduplatform-student",
            ["Identity:Otp:HmacKey"] = Convert.ToBase64String(new byte[32]),
            ["IdentityRateLimiting:HmacKey"] = Convert.ToBase64String(new byte[32]),
            ["AdminSecurity:TotpEncryptionKey"] = Convert.ToBase64String(new byte[31]),
            ["AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId"] = "bad key id",
            ["StudentSecurity:RefreshRecovery:ActiveKeyId"] = "student-v1",
            ["StudentSecurity:RefreshRecovery:Keys:student-v1"] = Convert.ToBase64String(new byte[16])
        }).Build();

        var exception = Assert.Throws<InvalidOperationException>(() => ProductionReadinessGuard.Validate(configuration));
        Assert.Contains("AdminSecurity:TotpEncryptionKey", exception.Message);
        Assert.Contains("AdminSecurity:MfaRecoveryResultEncryption:ActiveKeyId", exception.Message);
        Assert.Contains("StudentSecurity:RefreshRecovery:Keys:student-v1", exception.Message);
    }
}
