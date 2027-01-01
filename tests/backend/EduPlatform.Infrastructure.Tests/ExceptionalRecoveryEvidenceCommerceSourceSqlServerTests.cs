using EduPlatform.Application.Identity;
using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class ExceptionalRecoveryEvidenceCommerceSourceSqlServerTests
{
    [Fact]
    public async Task SourceCapturesPurchasesAttemptsAndLedgerOnlyForTheCaseOwner()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformRecoveryCommerce_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = "master" };
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}]";
            await create.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName };
        var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
            .UseSqlServer(databaseBuilder.ConnectionString).Options;

        try
        {
            var now = new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero);
            var owner = CreateStudent(now);
            var other = CreateStudent(now);
            var recoveryCase = ExceptionalRecoveryCase.Submit(owner.Id, "+989111111111", now);
            var otherCase = ExceptionalRecoveryCase.Submit(other.Id, "+989222222222", now);
            var teacher = TeacherProfile.Create(Guid.NewGuid(), "Recovery source teacher", now);
            var course = Course.Create(teacher.Id, "math", 7, "ریاضی هفتم", "دوره آزمایشی", now);
            var version = course.Versions.Single();
            var sectionId = version.AddSection("فصل اول", 0, now);
            version.AddLesson(sectionId, "درس اول", LessonContentKind.Text, "نمونه", null, 0, now);
            course.SubmitVersion(version.Id, now);
            course.ApproveVersion(version.Id, Guid.NewGuid(), now);

            var ownerPurchase = CoursePurchase.Create(owner.Id, course.Id, version.Id, teacher.Id,
                version.Title, version.VersionNumber, "IRR", 120_000, 20_000, 8_000, now);
            ownerPurchase.ConfirmVerifiedPayment("test-provider", "owner-payment-reference", "IRR",
                100_000, 5_000, now.AddMinutes(1));
            var ownerAttempt = PaymentAttempt.Create(ownerPurchase.Id, "test-provider",
                "owner-attempt-key", now, now.AddMinutes(30));
            ownerAttempt.MarkSucceeded("owner-payment-reference", now.AddMinutes(1));
            var ownerLedger = CourseRevenueLedgerTransaction.AllocateVerifiedPayment(ownerPurchase, now.AddMinutes(2));

            var otherPurchase = CoursePurchase.Create(other.Id, course.Id, version.Id, teacher.Id,
                version.Title, version.VersionNumber, "IRR", 90_000, 10_000, 7_000, now);
            otherPurchase.ConfirmVerifiedPayment("test-provider", "other-payment-reference", "IRR",
                80_000, 4_000, now.AddMinutes(1));
            var otherAttempt = PaymentAttempt.Create(otherPurchase.Id, "test-provider",
                "other-attempt-key", now, now.AddMinutes(30));
            otherAttempt.MarkSucceeded("other-payment-reference", now.AddMinutes(1));
            var otherLedger = CourseRevenueLedgerTransaction.AllocateVerifiedPayment(otherPurchase, now.AddMinutes(2));

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.StudentAccounts.AddRange(owner, other);
                setup.TeacherProfiles.Add(teacher);
                setup.Courses.Add(course);
                setup.ExceptionalRecoveryCases.AddRange(recoveryCase, otherCase);
                await setup.SaveChangesAsync();

                setup.CoursePurchases.AddRange(ownerPurchase, otherPurchase);
                await setup.SaveChangesAsync();

                setup.PaymentAttempts.AddRange(ownerAttempt, otherAttempt);
                setup.CourseRevenueLedgerTransactions.AddRange(ownerLedger, otherLedger);
                await setup.SaveChangesAsync();
            }

            await using (var db = new EduPlatformDbContext(options))
            {
                var snapshot = await new ExceptionalRecoveryEvidenceSource(db)
                    .ReadForCaseAsync(recoveryCase.Id, CancellationToken.None);

                Assert.NotNull(snapshot);
                var purchase = Assert.Single(snapshot.Purchases);
                Assert.Equal(ownerPurchase.Id, purchase.PurchaseId);
                Assert.Equal(owner.Id, snapshot.StudentAccountId);
                Assert.Equal(120_000, purchase.ListPriceToman);
                Assert.Equal(20_000, purchase.DiscountToman);
                Assert.Equal(100_000, purchase.AmountDueToman);
                Assert.Equal(5_000, purchase.GatewayFeeToman);
                Assert.Equal("owner-payment-reference", purchase.ProviderTransactionReference);

                var attempt = Assert.Single(snapshot.PaymentAttempts);
                Assert.Equal(ownerAttempt.Id, attempt.AttemptId);
                Assert.Equal(ownerPurchase.Id, attempt.PurchaseId);
                Assert.Equal(PaymentAttemptStatus.Succeeded, attempt.Status);
                Assert.Equal("owner-payment-reference", attempt.ProviderPaymentReference);

                var ledger = Assert.Single(snapshot.RevenueLedger);
                Assert.Equal(ownerLedger.Id, ledger.LedgerId);
                Assert.Equal(ownerPurchase.Id, ledger.PurchaseId);
                Assert.Equal(100_000, ledger.GrossToman);
                Assert.Equal(5_000, ledger.GatewayFeeToman);
                Assert.Equal(95_000, ledger.NetToman);
                Assert.Equal(3, ledger.Lines.Count);
                Assert.Equal(95_000, ledger.Lines.Where(x => x.Direction == LedgerEntryDirection.Debit).Sum(x => x.AmountToman));
                Assert.Equal(95_000, ledger.Lines.Where(x => x.Direction == LedgerEntryDirection.Credit).Sum(x => x.AmountToman));

                Assert.DoesNotContain(snapshot.Purchases, x => x.PurchaseId == otherPurchase.Id);
                Assert.DoesNotContain(snapshot.PaymentAttempts, x => x.AttemptId == otherAttempt.Id);
                Assert.DoesNotContain(snapshot.RevenueLedger, x => x.LedgerId == otherLedger.Id);
                Assert.DoesNotContain(snapshot.Purchases, x => x.ProviderTransactionReference == "other-payment-reference");
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static StudentAccount CreateStudent(DateTimeOffset now)
    {
        var student = StudentAccount.Create(
            "+989" + Random.Shared.NextInt64(100000000, 999999999), now);
        student.VerifyPhone();
        return student;
    }
}
