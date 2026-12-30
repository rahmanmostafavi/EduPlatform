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
        Assert.Contains("Distributed SQL-backed OTP", exception.Message);
    }

    [Fact]
    public void ProductionStartupRemainsBlockedEvenWhenJwtAndSqlAreConfiguredUntilOtpIsProductionReady()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:EduPlatform"] = "Server=localhost;Database=EduPlatform;Integrated Security=true;TrustServerCertificate=true",
            ["Authentication:SigningKey"] = new string('k', 32),
            ["Authentication:Issuer"] = "https://api.eduplatform.example",
            ["Authentication:Audience"] = "eduplatform-student",
            ["Identity:Otp:HmacKey"] = Convert.ToBase64String(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray())
        }).Build();
        var exception = Assert.Throws<InvalidOperationException>(() => ProductionReadinessGuard.Validate(configuration));
        Assert.Contains("Distributed SQL-backed OTP", exception.Message);
        Assert.Contains("production delivery provider", exception.Message);
    }
}
