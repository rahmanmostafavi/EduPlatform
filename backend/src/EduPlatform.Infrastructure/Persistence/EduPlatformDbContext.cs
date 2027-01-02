using EduPlatform.Domain.Identity;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Commerce;
using Microsoft.EntityFrameworkCore;

namespace EduPlatform.Infrastructure.Persistence;

public sealed class EduPlatformDbContext(DbContextOptions<EduPlatformDbContext> options) : DbContext(options)
{
    public DbSet<CoursePurchase> CoursePurchases => Set<CoursePurchase>();
    public DbSet<CheckoutIdempotencyRecord> CheckoutIdempotencyRecords => Set<CheckoutIdempotencyRecord>();
    public DbSet<CourseOffer> CourseOffers => Set<CourseOffer>();
    public DbSet<CourseEntitlement> CourseEntitlements => Set<CourseEntitlement>();
    public DbSet<OfflineMediaLicense> OfflineMediaLicenses => Set<OfflineMediaLicense>();
    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();
    public DbSet<CourseRevenueLedgerTransaction> CourseRevenueLedgerTransactions => Set<CourseRevenueLedgerTransaction>();
    public DbSet<CourseRevenueLedgerLine> CourseRevenueLedgerLines => Set<CourseRevenueLedgerLine>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseVersion> CourseVersions => Set<CourseVersion>();
    public DbSet<CourseSection> CourseSections => Set<CourseSection>();
    public DbSet<CourseLesson> CourseLessons => Set<CourseLesson>();

    public DbSet<StudentAccount> StudentAccounts => Set<StudentAccount>();
    public DbSet<StudentPhoneChangeRequest> StudentPhoneChangeRequests => Set<StudentPhoneChangeRequest>();
    public DbSet<ExceptionalRecoveryCase> ExceptionalRecoveryCases => Set<ExceptionalRecoveryCase>();
    public DbSet<ExceptionalRecoveryEvidence> ExceptionalRecoveryEvidence => Set<ExceptionalRecoveryEvidence>();
    public DbSet<ExceptionalRecoveryEvidenceAccess> ExceptionalRecoveryEvidenceAccess => Set<ExceptionalRecoveryEvidenceAccess>();
    public DbSet<ExceptionalRecoveryLegalHoldEvent> ExceptionalRecoveryLegalHoldEvents => Set<ExceptionalRecoveryLegalHoldEvent>();
    public DbSet<OtpChallenge> OtpChallenges => Set<OtpChallenge>();
    public DbSet<TeacherProfile> TeacherProfiles => Set<TeacherProfile>();
    public DbSet<TeacherAccount> TeacherAccounts => Set<TeacherAccount>();
    public DbSet<TeacherSession> TeacherSessions => Set<TeacherSession>();
    public DbSet<ConsumedTeacherRefreshToken> ConsumedTeacherRefreshTokens => Set<ConsumedTeacherRefreshToken>();
    public DbSet<StudentSession> StudentSessions => Set<StudentSession>();
    public DbSet<SecurityAuditEvent> SecurityAuditEvents => Set<SecurityAuditEvent>();
    public DbSet<ConsumedStudentRefreshToken> ConsumedStudentRefreshTokens => Set<ConsumedStudentRefreshToken>();
    public DbSet<AdminAccount> AdminAccounts => Set<AdminAccount>();
    public DbSet<AdminMfaRecoveryResult> AdminMfaRecoveryResults => Set<AdminMfaRecoveryResult>();
    public DbSet<AdminSession> AdminSessions => Set<AdminSession>();
    public DbSet<AdminRecoveryCode> AdminRecoveryCodes => Set<AdminRecoveryCode>();
    public DbSet<ConsumedAdminRefreshToken> ConsumedAdminRefreshTokens => Set<ConsumedAdminRefreshToken>();
    public DbSet<AdminRole> AdminRoles => Set<AdminRole>();
    public DbSet<AdminPermission> AdminPermissions => Set<AdminPermission>();
    public DbSet<AdminRolePermission> AdminRolePermissions => Set<AdminRolePermission>();
    public DbSet<AdminAccountRole> AdminAccountRoles => Set<AdminAccountRole>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var account = modelBuilder.Entity<StudentAccount>();
        account.ToTable("StudentAccounts", "identity");
        account.HasKey(x => x.Id);
        account.Property(x => x.Id).ValueGeneratedNever();
        account.Property(x => x.PhoneNumberE164).HasMaxLength(13).IsRequired();
        account.HasIndex(x => x.PhoneNumberE164).IsUnique();
        account.Property(x => x.CreatedAt).IsRequired();
        account.Property(x => x.Status).HasConversion<int>().IsRequired();
        account.Property(x => x.DeletedAt);

        modelBuilder.ApplyConfiguration(new StudentPhoneChangeRequestConfiguration());
        modelBuilder.ApplyConfiguration(new ExceptionalRecoveryCaseConfiguration());
        modelBuilder.ApplyConfiguration(new ExceptionalRecoveryEvidenceConfiguration());
        modelBuilder.ApplyConfiguration(new ExceptionalRecoveryEvidenceAccessConfiguration());
        modelBuilder.ApplyConfiguration(new ExceptionalRecoveryLegalHoldEventConfiguration());
        modelBuilder.ApplyConfiguration(new OtpChallengeConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherProfileConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherAccountConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherSessionConfiguration());
        modelBuilder.ApplyConfiguration(new ConsumedTeacherRefreshTokenConfiguration());
        modelBuilder.ApplyConfiguration(new CoursePurchaseConfiguration());
        modelBuilder.ApplyConfiguration(new CheckoutIdempotencyRecordConfiguration());
        modelBuilder.ApplyConfiguration(new CourseOfferConfiguration());
        modelBuilder.ApplyConfiguration(new CourseEntitlementConfiguration());
        modelBuilder.ApplyConfiguration(new OfflineMediaLicenseConfiguration());
        modelBuilder.ApplyConfiguration(new PaymentAttemptConfiguration());
        modelBuilder.ApplyConfiguration(new CourseRevenueLedgerTransactionConfiguration());
        modelBuilder.ApplyConfiguration(new CourseRevenueLedgerLineConfiguration());
        modelBuilder.ApplyConfiguration(new CourseConfiguration());
        modelBuilder.ApplyConfiguration(new CourseVersionConfiguration());
        modelBuilder.ApplyConfiguration(new CourseSectionConfiguration());
        modelBuilder.ApplyConfiguration(new CourseLessonConfiguration());
        modelBuilder.ApplyConfiguration(new StudentSessionConfiguration());
        modelBuilder.ApplyConfiguration(new SecurityAuditEventConfiguration());
        modelBuilder.ApplyConfiguration(new ConsumedStudentRefreshTokenConfiguration());
        modelBuilder.ApplyConfiguration(new AdminAccountConfiguration());
        modelBuilder.ApplyConfiguration(new AdminMfaRecoveryResultConfiguration());
        modelBuilder.ApplyConfiguration(new AdminSessionConfiguration());
        modelBuilder.ApplyConfiguration(new AdminRecoveryCodeConfiguration());
        modelBuilder.ApplyConfiguration(new ConsumedAdminRefreshTokenConfiguration());
        modelBuilder.ApplyConfiguration(new AdminRoleConfiguration());
        modelBuilder.ApplyConfiguration(new AdminPermissionConfiguration());
        modelBuilder.ApplyConfiguration(new AdminRolePermissionConfiguration());
        modelBuilder.ApplyConfiguration(new AdminAccountRoleConfiguration());
    }
}
