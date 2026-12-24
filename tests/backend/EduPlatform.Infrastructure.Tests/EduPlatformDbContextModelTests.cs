using EduPlatform.Domain.Identity;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Commerce;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class EduPlatformDbContextModelTests
{
    [Fact]
    public void CourseContentMapsToContentSchemaWithUniqueOrderAndRestrictedDeletes()
    {
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(local);Database=EduPlatform_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new EduPlatformDbContext(options);
        var course = context.Model.FindEntityType(typeof(Course));
        var version = context.Model.FindEntityType(typeof(CourseVersion));
        var section = context.Model.FindEntityType(typeof(CourseSection));
        var lesson = context.Model.FindEntityType(typeof(CourseLesson));

        Assert.NotNull(course);
        Assert.NotNull(version);
        Assert.NotNull(section);
        Assert.NotNull(lesson);
        Assert.Equal("content", course.GetSchema());
        Assert.Equal("Courses", course.GetTableName());
        Assert.Contains(version.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == nameof(CourseVersion.VersionNumber)));
        Assert.Contains(section.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == nameof(CourseSection.SortOrder)));
        Assert.Contains(lesson.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == nameof(CourseLesson.SortOrder)));
        Assert.All(course.GetForeignKeys(), foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
        Assert.All(version.GetForeignKeys(), foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
        Assert.All(section.GetForeignKeys(), foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
    }

    [Fact]
    public void StudentSessionMapsWithUniqueRefreshHashAndRowVersion()
    {
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(local);Database=EduPlatform_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new EduPlatformDbContext(options);
        var entity = context.Model.FindEntityType(typeof(StudentSession));

        Assert.NotNull(entity);
        Assert.Equal("StudentSessions", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        var refreshHashIndex = Assert.Single(entity.GetIndexes(), index =>
            index.Properties.Any(property => property.Name == nameof(StudentSession.RefreshTokenHash)));
        Assert.True(refreshHashIndex.IsUnique);
        var rowVersion = entity.FindProperty(nameof(StudentSession.RowVersion));
        Assert.NotNull(rowVersion);
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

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
    [Fact]
    public void CoursePurchaseMapsToCommerceSchemaWithUniqueProviderTransactionAndRestrictedOwnership()
    {
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(local);Database=EduPlatform_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new EduPlatformDbContext(options);
        var entity = context.Model.FindEntityType(typeof(CoursePurchase));

        Assert.NotNull(entity);
        Assert.Equal("CoursePurchases", entity.GetTableName());
        Assert.Equal("commerce", entity.GetSchema());
        var transactionIndex = Assert.Single(entity.GetIndexes(), index =>
            index.Properties.Any(property => property.Name == nameof(CoursePurchase.ProviderTransactionReference)));
        Assert.True(transactionIndex.IsUnique);
        Assert.NotNull(transactionIndex.GetFilter());
        Assert.Contains(entity.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Any(property => property.Name == nameof(CoursePurchase.StudentAccountId)) &&
            foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
        Assert.Contains(entity.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Any(property => property.Name == nameof(CoursePurchase.CourseId)) &&
            foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
        Assert.Contains(entity.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Any(property => property.Name == nameof(CoursePurchase.CourseVersionId)) &&
            foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
    }

}
