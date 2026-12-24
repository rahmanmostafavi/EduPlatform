using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class EduPlatformDbContextModelTests
{
    [Fact]
    public void StudentAccountMapsToIdentitySchemaWithUniquePhoneIndex()
    {
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(local);Database=EduPlatform_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new EduPlatformDbContext(options);
        var entity = context.Model.FindEntityType(typeof(StudentAccount));

        Assert.NotNull(entity);
        Assert.Equal("StudentAccounts", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        var phoneIndex = Assert.Single(entity.GetIndexes(), index =>
            index.Properties.Any(property => property.Name == nameof(StudentAccount.PhoneNumberE164)));
        Assert.True(phoneIndex.IsUnique);
    }
}
