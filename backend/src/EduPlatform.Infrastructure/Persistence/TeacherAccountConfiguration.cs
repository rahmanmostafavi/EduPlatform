using EduPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class TeacherAccountConfiguration : IEntityTypeConfiguration<TeacherAccount>
{
    public void Configure(EntityTypeBuilder<TeacherAccount> account)
    {
        account.ToTable("TeacherAccounts", "identity");
        account.HasKey(x => x.Id);
        account.Property(x => x.Id).ValueGeneratedNever();
        account.Property(x => x.PhoneNumberE164).HasMaxLength(13).IsRequired();
        account.HasIndex(x => x.PhoneNumberE164).IsUnique();
        account.Property(x => x.CreatedAt).IsRequired();
        account.Property(x => x.Status).HasConversion<int>().IsRequired();
        account.HasOne<TeacherProfile>()
            .WithOne()
            .HasForeignKey<TeacherAccount>(x => x.Id)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
