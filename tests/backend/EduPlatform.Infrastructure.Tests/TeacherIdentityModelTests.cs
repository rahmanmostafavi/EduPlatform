using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class TeacherIdentityModelTests
{
    private static readonly DbContextOptions<EduPlatformDbContext> Options =
        new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(localdb)\\\\MSSQLLocalDB;Database=EduPlatformModelTests;Trusted_Connection=True")
            .Options;

    [Fact]
    public void TeacherAccountHasUniquePhoneAndOneToOneProfileRelationship()
    {
        using var context = new EduPlatformDbContext(Options);
        var entity = context.Model.FindEntityType(typeof(TeacherAccount));
        Assert.NotNull(entity);

        var phoneIndex = Assert.Single(entity!.GetIndexes().Where(index =>
            index.Properties.Select(property => property.Name).SequenceEqual([nameof(TeacherAccount.PhoneNumberE164)])));
        Assert.True(phoneIndex.IsUnique);

        var profileForeignKey = Assert.Single(entity.GetForeignKeys().Where(foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(TeacherProfile)));
        Assert.Equal(DeleteBehavior.Restrict, profileForeignKey.DeleteBehavior);
        Assert.Equal(nameof(TeacherAccount.Id), Assert.Single(profileForeignKey.Properties).Name);
        Assert.Equal(nameof(TeacherProfile.Id), Assert.Single(profileForeignKey.PrincipalKey.Properties).Name);
    }

    [Fact]
    public void TeacherSessionsHaveConcurrencyTokenAndRestrictedAccountRelationship()
    {
        using var context = new EduPlatformDbContext(Options);
        var entity = context.Model.FindEntityType(typeof(TeacherSession));
        Assert.NotNull(entity);

        var rowVersion = entity!.FindProperty(nameof(TeacherSession.RowVersion));
        Assert.NotNull(rowVersion);
        Assert.True(rowVersion!.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);

        var accountForeignKey = Assert.Single(entity.GetForeignKeys().Where(foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(TeacherAccount)));
        Assert.Equal(DeleteBehavior.Restrict, accountForeignKey.DeleteBehavior);
    }

    [Fact]
    public void CourseOwnerReferencesTeacherProfileWithRestrictedDelete()
    {
        using var context = new EduPlatformDbContext(Options);
        var entity = context.Model.FindEntityType(typeof(Course));
        Assert.NotNull(entity);

        var teacherForeignKey = Assert.Single(entity!.GetForeignKeys().Where(foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(TeacherProfile)));
        Assert.Equal(DeleteBehavior.Restrict, teacherForeignKey.DeleteBehavior);
        Assert.Equal(nameof(Course.OwnerTeacherId), Assert.Single(teacherForeignKey.Properties).Name);
    }
}
