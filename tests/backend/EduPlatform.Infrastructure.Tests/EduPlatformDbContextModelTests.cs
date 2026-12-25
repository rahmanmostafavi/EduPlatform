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
        using var context = CreateContext();
        var course = context.Model.FindEntityType(typeof(Course));
        var version = context.Model.FindEntityType(typeof(CourseVersion));
        var section = context.Model.FindEntityType(typeof(CourseSection));
        var lesson = context.Model.FindEntityType(typeof(CourseLesson));
        var teacherProfile = context.Model.FindEntityType(typeof(TeacherProfile));

        Assert.NotNull(course);
        Assert.NotNull(version);
        Assert.NotNull(section);
        Assert.NotNull(lesson);
        Assert.NotNull(teacherProfile);
        Assert.Equal("identity", teacherProfile.GetSchema());
        Assert.Equal("TeacherProfiles", teacherProfile.GetTableName());
        Assert.Equal("content", course.GetSchema());
        Assert.Equal("Courses", course.GetTableName());
        Assert.Contains(version.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == nameof(CourseVersion.VersionNumber)));
        Assert.Contains(section.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == nameof(CourseSection.SortOrder)));
        Assert.Contains(lesson.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == nameof(CourseLesson.SortOrder)));
        Assert.Contains(course.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(TeacherProfile) &&
            foreignKey.Properties.Any(property => property.Name == nameof(Course.OwnerTeacherId)) &&
            foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
        Assert.All(course.GetForeignKeys(), foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
        Assert.All(version.GetForeignKeys(), foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
        Assert.All(section.GetForeignKeys(), foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
    }

    [Fact]
    public void TeacherSessionMapsWithUniqueRefreshHashAndRowVersion()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(TeacherSession));

        Assert.NotNull(entity);
        Assert.Equal("TeacherSessions", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        var refreshHashIndex = Assert.Single(entity.GetIndexes(), index => index.Properties.Any(property => property.Name == nameof(TeacherSession.RefreshTokenHash)));
        Assert.True(refreshHashIndex.IsUnique);
        var rowVersion = entity.FindProperty(nameof(TeacherSession.RowVersion));
        Assert.NotNull(rowVersion);
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
        Assert.Contains(entity.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(TeacherAccount) &&
            foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
    }

    [Fact]
    public void ConsumedTeacherRefreshTokenMapsWithHashPrimaryKeyAndIndexes()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(ConsumedTeacherRefreshToken));

        Assert.NotNull(entity);
        Assert.Equal("ConsumedTeacherRefreshTokens", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        Assert.Equal(nameof(ConsumedTeacherRefreshToken.TokenHash), Assert.Single(entity.FindPrimaryKey()!.Properties).Name);
        Assert.Contains(entity.GetIndexes(), index => index.Properties.Any(property => property.Name == nameof(ConsumedTeacherRefreshToken.TokenFamilyId)));
        Assert.Contains(entity.GetIndexes(), index => index.Properties.Any(property => property.Name == nameof(ConsumedTeacherRefreshToken.ExpiresAt)));
    }

    [Fact]
    public void StudentSessionMapsWithUniqueRefreshHashAndRowVersion()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(StudentSession));

        Assert.NotNull(entity);
        Assert.Equal("StudentSessions", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        var refreshHashIndex = Assert.Single(entity.GetIndexes(), index => index.Properties.Any(property => property.Name == nameof(StudentSession.RefreshTokenHash)));
        Assert.True(refreshHashIndex.IsUnique);
        var rowVersion = entity.FindProperty(nameof(StudentSession.RowVersion));
        Assert.NotNull(rowVersion);
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

    [Fact]
    public void TeacherAccountMapsToProfileWithUniquePhoneIndex()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(TeacherAccount));

        Assert.NotNull(entity);
        Assert.Equal("TeacherAccounts", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        var phoneIndex = Assert.Single(entity.GetIndexes(), index => index.Properties.Any(property => property.Name == nameof(TeacherAccount.PhoneNumberE164)));
        Assert.True(phoneIndex.IsUnique);
        var profileForeignKey = Assert.Single(entity.GetForeignKeys());
        Assert.Equal(typeof(TeacherProfile), profileForeignKey.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, profileForeignKey.DeleteBehavior);
        Assert.True(profileForeignKey.IsUnique);
    }

    [Fact]
    public void StudentAccountMapsToIdentitySchemaWithUniquePhoneIndex()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(StudentAccount));

        Assert.NotNull(entity);
        Assert.Equal("StudentAccounts", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        var phoneIndex = Assert.Single(entity.GetIndexes(), index => index.Properties.Any(property => property.Name == nameof(StudentAccount.PhoneNumberE164)));
        Assert.True(phoneIndex.IsUnique);
    }

    [Fact]
    public void CoursePurchaseMapsToCommerceSchemaWithUniqueProviderTransactionAndRestrictedOwnership()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(CoursePurchase));

        Assert.NotNull(entity);
        Assert.Equal("CoursePurchases", entity.GetTableName());
        Assert.Equal("commerce", entity.GetSchema());
        var transactionIndex = Assert.Single(entity.GetIndexes(), index => index.Properties.Any(property => property.Name == nameof(CoursePurchase.ProviderTransactionReference)));
        Assert.True(transactionIndex.IsUnique);
        Assert.NotNull(transactionIndex.GetFilter());
        var openPurchaseIndex = Assert.Single(entity.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { nameof(CoursePurchase.StudentAccountId), nameof(CoursePurchase.CourseVersionId) }));
        Assert.True(openPurchaseIndex.IsUnique);
        Assert.Equal("[Status] IN (1, 2)", openPurchaseIndex.GetFilter());
        Assert.Contains(entity.GetForeignKeys(), foreignKey => foreignKey.Properties.Any(property => property.Name == nameof(CoursePurchase.StudentAccountId)) && foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
        Assert.Contains(entity.GetForeignKeys(), foreignKey => foreignKey.Properties.Any(property => property.Name == nameof(CoursePurchase.CourseId)) && foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
        Assert.Contains(entity.GetForeignKeys(), foreignKey => foreignKey.Properties.Any(property => property.Name == nameof(CoursePurchase.CourseVersionId)) && foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
    }

    [Fact]
    public void CourseEntitlementMapsToCommerceSchemaWithUniqueOwnershipAndRestrictedDeletes()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(CourseEntitlement));

        Assert.NotNull(entity);
        Assert.Equal("CourseEntitlements", entity.GetTableName());
        Assert.Equal("commerce", entity.GetSchema());
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] {
                nameof(CourseEntitlement.StudentAccountId), nameof(CourseEntitlement.CourseVersionId) }));
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique &&
            index.Properties.Any(property => property.Name == nameof(CourseEntitlement.CoursePurchaseId)));
        Assert.All(entity.GetForeignKeys(), foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
    }

    [Fact]
    public void PaymentAttemptMapsWithUniqueProviderIdempotencyAndPaymentReference()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(PaymentAttempt));
        Assert.NotNull(entity);
        Assert.Equal("PaymentAttempts", entity.GetTableName());
        Assert.Equal("commerce", entity.GetSchema());
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] {
                nameof(PaymentAttempt.ProviderCode), nameof(PaymentAttempt.IdempotencyKey) }));
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] {
                nameof(PaymentAttempt.ProviderCode), nameof(PaymentAttempt.ProviderPaymentReference) }));
        Assert.Contains(entity.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Any(property => property.Name == nameof(PaymentAttempt.CoursePurchaseId)) &&
            foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
    }

    private static EduPlatformDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(local);Database=EduPlatform_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new EduPlatformDbContext(options);
    }
}
