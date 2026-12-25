using System.Text;
using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class AdminCredentialSecurityTests
{
    [Fact]
    public void PasswordHasherRequiresSixteenCharactersAndVerifiesOnlyMatchingPassword()
    {
        var hasher = new AdminPasswordHasher();
        Assert.Throws<ArgumentException>(() => hasher.Hash("short"));

        var hash = hasher.Hash("correct horse battery staple");
        Assert.NotEqual("correct horse battery staple", hash);
        Assert.True(hasher.Verify("correct horse battery staple", hash));
        Assert.False(hasher.Verify("incorrect horse battery staple", hash));
        Assert.False(hasher.Verify("correct horse battery staple", "not-a-valid-hash"));
    }

    [Fact]
    public void TotpVerifierMatchesRfc6238Sha1TestVector()
    {
        var service = new AdminTotpService(CreateConfiguration());
        var timestamp = DateTimeOffset.FromUnixTimeSeconds(59);

        Assert.True(service.VerifyCode("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", "287082", timestamp));
        Assert.Equal(1L, service.FindMatchingTimeStep("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", "287082", timestamp));
        Assert.Null(service.FindMatchingTimeStep("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", "287083", timestamp));
        Assert.False(service.VerifyCode("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", "287083", timestamp));
    }

    [Fact]
    public void TotpSecretIsEncryptedAndCanBeDecryptedOnlyWithConfiguredKey()
    {
        var service = new AdminTotpService(CreateConfiguration());
        var secret = service.GenerateSecret();

        var encrypted = service.ProtectSecret(secret);

        Assert.NotEqual(secret, encrypted);
        Assert.Equal(secret, service.UnprotectSecret(encrypted));
    }

    [Fact]
    public void TotpSecretEncryptionFailsClosedWithoutDeploymentKey()
    {
        var service = new AdminTotpService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build());

        Assert.Throws<InvalidOperationException>(() => service.ProtectSecret("secret"));
    }

    [Fact]
    public void RecoveryCodesAreUniqueAndHashed()
    {
        var generator = new AdminRecoveryCodeGenerator();
        var codes = generator.Generate(10);

        Assert.Equal(10, codes.Count);
        Assert.Equal(10, codes.Distinct(StringComparer.Ordinal).Count());
        Assert.All(codes, code => Assert.Equal(20, code.Length));
        Assert.NotEqual(codes[0], generator.Hash(codes[0]));
        Assert.Equal(generator.Hash(codes[0]), generator.Hash(codes[0].ToLowerInvariant()));
    }

    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminSecurity:TotpEncryptionKey"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("0123456789ABCDEF0123456789ABCDEF"))
            })
            .Build();
}
