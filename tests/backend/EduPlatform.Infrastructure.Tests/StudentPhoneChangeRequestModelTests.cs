using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class StudentPhoneChangeRequestModelTests
{
    [Fact]
    public void PhoneChangeRequestMapsToIdentitySchemaWithFilteredUniquenessIndexes()
    {
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer("Server=(local);Database=EduPlatform_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var context = new EduPlatformDbContext(options);
        var entity = context.Model.FindEntityType(typeof(StudentPhoneChangeRequest));

        Assert.NotNull(entity);
        Assert.Equal("StudentPhoneChangeRequests", entity.GetTableName());
        Assert.Equal("identity", entity.GetSchema());
        Assert.Equal("int", entity.FindProperty(nameof(StudentPhoneChangeRequest.Status))!.GetColumnType());
        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique &&
            index.GetFilter() == "[Status] = 1" &&
            index.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { nameof(StudentPhoneChangeRequest.StudentAccountId) }));
        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique &&
            index.GetFilter() == "[Status] = 1" &&
            index.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { nameof(StudentPhoneChangeRequest.NewPhoneNumberE164) }));
    }
}
