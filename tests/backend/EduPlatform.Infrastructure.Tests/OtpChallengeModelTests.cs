using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class OtpChallengeModelTests
{
    [Fact]
    public void OtpChallengeMapsToIdentitySchemaWithPurposeAndCleanupIndexes()
    {
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(local);Database=EduPlatform_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var context = new EduPlatformDbContext(options);
        var entity = context.Model.FindEntityType(typeof(OtpChallenge));

        Assert.NotNull(entity);
        Assert.Equal("OtpChallenges", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        Assert.Equal("varbinary(32)", entity.FindProperty(nameof(OtpChallenge.CodeHash))!.GetColumnType());
        Assert.Contains(entity.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { nameof(OtpChallenge.PhoneNumberE164), nameof(OtpChallenge.Purpose), nameof(OtpChallenge.CreatedAt) }));
        Assert.Contains(entity.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { nameof(OtpChallenge.Status), nameof(OtpChallenge.ExpiresAt) }));
    }
}
