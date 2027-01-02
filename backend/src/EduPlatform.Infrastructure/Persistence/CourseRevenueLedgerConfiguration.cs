using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class CourseRevenueLedgerTransactionConfiguration : IEntityTypeConfiguration<CourseRevenueLedgerTransaction>
{
    public void Configure(EntityTypeBuilder<CourseRevenueLedgerTransaction> entity)
    {
        entity.ToTable("CourseRevenueLedgerTransactions", "commerce", table =>
        {
            table.HasCheckConstraint("CK_CourseRevenueLedgerTransactions_Amounts",
                "[GrossAmount] >= 0 AND [GatewayFeeAmount] >= 0 AND [GatewayFeeAmount] <= [GrossAmount] AND [NetAmount] = [GrossAmount] - [GatewayFeeAmount]");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.SourceReference).HasMaxLength(100).IsRequired();
        entity.Property(x => x.CurrencyCode).HasColumnType("char(3)").IsRequired();
        entity.Property(x => x.GrossAmount).IsRequired();
        entity.Property(x => x.GatewayFeeAmount).IsRequired();
        entity.Property(x => x.NetAmount).IsRequired();
        entity.Property(x => x.PostedAt).IsRequired();
        entity.HasIndex(x => x.CoursePurchaseId).IsUnique();
        entity.HasIndex(x => x.SourceReference).IsUnique();
        entity.HasOne<CoursePurchase>().WithMany()
            .HasForeignKey(x => x.CoursePurchaseId).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(x => x.Lines).WithOne()
            .HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CourseRevenueLedgerLineConfiguration : IEntityTypeConfiguration<CourseRevenueLedgerLine>
{
    public void Configure(EntityTypeBuilder<CourseRevenueLedgerLine> entity)
    {
        entity.ToTable("CourseRevenueLedgerLines", "commerce", table =>
        {
            table.HasCheckConstraint("CK_CourseRevenueLedgerLines_LineNumber", "[LineNumber] > 0");
            table.HasCheckConstraint("CK_CourseRevenueLedgerLines_Amount", "[Amount] >= 0");
            table.HasCheckConstraint("CK_CourseRevenueLedgerLines_Direction", "[Direction] IN (1, 2)");
        });
        entity.HasKey(x => new { x.TransactionId, x.LineNumber });
        entity.Property(x => x.TransactionId).ValueGeneratedNever();
        entity.Property(x => x.LineNumber).ValueGeneratedNever();
        entity.Property(x => x.AccountCode).HasMaxLength(40).IsRequired();
        entity.Property(x => x.Direction).HasConversion<int>().IsRequired();
        entity.Property(x => x.Amount).IsRequired();
        entity.HasIndex(x => new { x.TransactionId, x.AccountCode }).IsUnique();
    }
}
