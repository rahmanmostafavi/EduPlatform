using EduPlatform.Application.Commerce;
using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class PaymentAttemptInquiryLeaseConcurrencySqlServerTests
{
    private sealed class TwoPartyGate
    {
        private readonly TaskCompletionSource _released =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;

        public async Task ArriveAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrivals) == 2)
                _released.TrySetResult();

            await _released.Task.WaitAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task ConcurrentWorkersClaimEachDueAttemptAtMostOnceAndWithoutOverlap()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("EDUPLATFORM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnectionString)) return;

        var databaseName = $"EduPlatformPaymentLeaseRace_{Guid.NewGuid():N}";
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
            .UseSqlServer(databaseBuilder.ConnectionString)
            .Options;

        try
        {
            var now = DateTimeOffset.UtcNow;
            var student = StudentAccount.Create("+989123456789", now.AddDays(-2));
            student.VerifyPhone();
            var teacher = TeacherProfile.Create(Guid.NewGuid(), "Payment lease integration teacher", now.AddDays(-2));
            var course = Course.Create(teacher.Id, "mathematics", 7, "Mathematics 7", "Integration test course", now.AddDays(-2));
            var version = course.Versions.Single();
            var purchase = CoursePurchase.Create(
                student.Id, course.Id, version.Id, teacher.Id, "Mathematics 7", 1,
                "IRR", 100_000, 0, 8_000, now.AddDays(-1));
            const int attemptCount = 8;
            var attempts = Enumerable.Range(0, attemptCount)
                .Select(index => PaymentAttempt.Create(
                    purchase.Id, "test-provider", $"lease-race-{index}", now.AddMinutes(-3), now.AddMinutes(30)))
                .ToArray();
            var attemptIds = attempts.Select(attempt => attempt.Id).ToArray();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
                // Payment inquiry lease changes are delivered as an idempotent deployment SQL script,
                // not an EF Core migration. Apply the same script in this isolated integration database.
                var repositoryRoot = FindRepositoryRoot();
                var leaseMigrationPath = Path.Combine(repositoryRoot, "backend", "database", "migrations",
                    "202612310005_AddPaymentInquiryLeases.sql");
                var leaseMigration = await File.ReadAllTextAsync(leaseMigrationPath);
                await using (var migrationConnection = new SqlConnection(databaseBuilder.ConnectionString))
                {
                    await migrationConnection.OpenAsync();
                    foreach (var batch in Regex.Split(leaseMigration,
                        @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                        .Where(batch => !string.IsNullOrWhiteSpace(batch)))
                    {
                        await using var migrationCommand = migrationConnection.CreateCommand();
                        migrationCommand.CommandText = batch;
                        migrationCommand.CommandTimeout = 60;
                        await migrationCommand.ExecuteNonQueryAsync();
                    }
                }
                setup.StudentAccounts.Add(student);
                setup.TeacherProfiles.Add(teacher);
                setup.Courses.Add(course);
                setup.CoursePurchases.Add(purchase);
                setup.PaymentAttempts.AddRange(attempts);
                await setup.SaveChangesAsync();
            }

            var gate = new TwoPartyGate();
            var leaseOne = Guid.NewGuid();
            var leaseTwo = Guid.NewGuid();

            async Task<IReadOnlyList<Guid>> ClaimAsync(Guid leaseId)
            {
                await using var context = new EduPlatformDbContext(options);
                await gate.ArriveAsync(CancellationToken.None);
                var claimed = await new PaymentAttemptRepository(context).ClaimDueForInquiryAsync(
                    now, leaseId, now.AddMinutes(10), attemptCount, CancellationToken.None);
                return claimed.Select(item => item.AttemptId).ToArray();
            }

            var results = await Task.WhenAll(ClaimAsync(leaseOne), ClaimAsync(leaseTwo));
            var first = results[0];
            var second = results[1];

            Assert.Empty(first.Intersect(second));
            Assert.Equal(attemptCount, first.Count + second.Count);
            Assert.Equal(attemptCount, first.Concat(second).Distinct().Count());

            await using (var verify = new EduPlatformDbContext(options))
            {
                var persisted = await verify.PaymentAttempts.AsNoTracking()
                    .Where(item => attemptIds.Contains(item.Id))
                    .ToListAsync();

                Assert.Equal(attemptCount, persisted.Count);
                Assert.All(persisted, item =>
                    Assert.True(item.InquiryLeaseId == leaseOne || item.InquiryLeaseId == leaseTwo));
            }

            // A callback that commits first must invalidate the worker's already-issued lease.
            var callbackAttemptId = first.FirstOrDefault();
            if (callbackAttemptId == Guid.Empty)
                callbackAttemptId = second.First();
            Guid staleLeaseId;
            await using (var lookup = new EduPlatformDbContext(options))
            {
                staleLeaseId = (await lookup.PaymentAttempts.AsNoTracking()
                    .SingleAsync(item => item.Id == callbackAttemptId)).InquiryLeaseId!.Value;
            }

            var verification = new PaymentVerificationResult(
                true, "verified-provider-reference", "IRR", 100_000, 2_000, now.AddMinutes(1), null);
            await using (var callback = new EduPlatformDbContext(options))
            {
                await new CoursePaymentConfirmationRepository(callback)
                    .ConfirmVerifiedPaymentAsync(callbackAttemptId, verification, CancellationToken.None);
            }

            await using (var staleWorker = new EduPlatformDbContext(options))
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    new PaymentAttemptRepository(staleWorker).RecordInquiryAsync(
                        callbackAttemptId, staleLeaseId, "Pending", now.AddMinutes(2),
                        now.AddMinutes(3), "stale-worker", CancellationToken.None));
            }

            await using (var finalCheck = new EduPlatformDbContext(options))
            {
                var succeeded = await finalCheck.PaymentAttempts.AsNoTracking()
                    .SingleAsync(item => item.Id == callbackAttemptId);
                var paidPurchase = await finalCheck.CoursePurchases.AsNoTracking()
                    .SingleAsync(item => item.Id == purchase.Id);
                Assert.Equal(PaymentAttemptStatus.Succeeded, succeeded.Status);
                Assert.Null(succeeded.InquiryLeaseId);
                Assert.Null(succeeded.LastInquiryOutcome);
                Assert.Equal(CoursePurchaseStatus.Paid, paidPurchase.Status);
                Assert.Single(await finalCheck.CourseEntitlements.AsNoTracking()
                    .Where(item => item.CoursePurchaseId == purchase.Id).ToListAsync());

                var ledger = await finalCheck.CourseRevenueLedgerTransactions.AsNoTracking()
                    .Include(item => item.Lines)
                    .SingleAsync(item => item.CoursePurchaseId == purchase.Id);
                Assert.Equal(100_000, ledger.GrossAmount);
                Assert.Equal(2_000, ledger.GatewayFeeAmount);
                Assert.Equal(98_000, ledger.NetAmount);
                Assert.Equal(3, ledger.Lines.Count);
                Assert.Equal(78_400, ledger.Lines.Single(line => line.AccountCode == "teacher-payable").Amount);
                Assert.Equal(19_600, ledger.Lines.Single(line => line.AccountCode == "platform-revenue").Amount);
                Assert.Equal(98_000, ledger.Lines.Where(line => line.Direction == LedgerEntryDirection.Debit).Sum(line => line.Amount));
                Assert.Equal(98_000, ledger.Lines.Where(line => line.Direction == LedgerEntryDirection.Credit).Sum(line => line.Amount));

                // SQL triggers enforce append-only behavior even when callers bypass EF tracking.
                await using (var mutation = new EduPlatformDbContext(options))
                {
                    await Assert.ThrowsAsync<SqlException>(() => mutation.CourseRevenueLedgerTransactions
                        .Where(item => item.Id == ledger.Id)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.NetAmount, 1L)));
                }
                await using (var deletion = new EduPlatformDbContext(options))
                {
                    await Assert.ThrowsAsync<SqlException>(() => deletion.CourseRevenueLedgerLines
                        .Where(item => item.TransactionId == ledger.Id)
                        .ExecuteDeleteAsync());
                }

                // Repeated provider confirmation must reuse the original allocation, not append another one.
                await using (var duplicateCallback = new EduPlatformDbContext(options))
                {
                    await new CoursePaymentConfirmationRepository(duplicateCallback)
                        .ConfirmVerifiedPaymentAsync(callbackAttemptId, verification, CancellationToken.None);
                }
                await using (var duplicateCheck = new EduPlatformDbContext(options))
                {
                    Assert.Equal(1, await duplicateCheck.CourseRevenueLedgerTransactions
                        .CountAsync(item => item.CoursePurchaseId == purchase.Id));
                    Assert.Equal(3, await duplicateCheck.CourseRevenueLedgerLines
                        .CountAsync(item => item.TransactionId == ledger.Id));
                }
            }

            // Worker-first ordering: a valid inquiry result is committed before the provider callback.
            // The later verified callback must still complete the purchase and grant exactly one entitlement.
            // Use a distinct student for the same course: the entitlement model intentionally
            // permits only one entitlement per student/course, even across separate purchases.
            var secondStudent = StudentAccount.Create("+989123456780", now.AddDays(-1));
            secondStudent.VerifyPhone();
            var secondPurchase = CoursePurchase.Create(
                secondStudent.Id, course.Id, version.Id, teacher.Id, "Mathematics 7", 1,
                "IRR", 120_000, 0, 8_000, now.AddMinutes(-2));
            var secondAttempt = PaymentAttempt.Create(
                secondPurchase.Id, "test-provider", "lease-race-worker-first", now.AddMinutes(-1), now.AddMinutes(30));
            await using (var seedSecond = new EduPlatformDbContext(options))
            {
                seedSecond.StudentAccounts.Add(secondStudent);
                seedSecond.CoursePurchases.Add(secondPurchase);
                seedSecond.PaymentAttempts.Add(secondAttempt);
                await seedSecond.SaveChangesAsync();
            }

            var workerLease = Guid.NewGuid();
            IReadOnlyList<PaymentAttemptInquiryContext> workerClaim;
            await using (var worker = new EduPlatformDbContext(options))
            {
                workerClaim = await new PaymentAttemptRepository(worker).ClaimDueForInquiryAsync(
                    now, workerLease, now.AddMinutes(10), 1, CancellationToken.None);
                Assert.Contains(workerClaim, item => item.AttemptId == secondAttempt.Id);
                await new PaymentAttemptRepository(worker).RecordInquiryAsync(
                    secondAttempt.Id, workerLease, "Pending", now.AddMinutes(1),
                    now.AddMinutes(3), "provider-still-pending", CancellationToken.None);
            }

            var secondVerification = new PaymentVerificationResult(
                true, "verified-worker-first-reference", "IRR", 120_000, 2_400, now.AddMinutes(2), null);
            await using (var callbackAfterWorker = new EduPlatformDbContext(options))
            {
                await new CoursePaymentConfirmationRepository(callbackAfterWorker)
                    .ConfirmVerifiedPaymentAsync(secondAttempt.Id, secondVerification, CancellationToken.None);
            }

            await using (var workerFirstCheck = new EduPlatformDbContext(options))
            {
                var completedAttempt = await workerFirstCheck.PaymentAttempts.AsNoTracking()
                    .SingleAsync(item => item.Id == secondAttempt.Id);
                var completedPurchase = await workerFirstCheck.CoursePurchases.AsNoTracking()
                    .SingleAsync(item => item.Id == secondPurchase.Id);
                Assert.Equal(PaymentAttemptStatus.Succeeded, completedAttempt.Status);
                Assert.Null(completedAttempt.InquiryLeaseId);
                Assert.Equal("Pending", completedAttempt.LastInquiryOutcome);
                Assert.Equal(CoursePurchaseStatus.Paid, completedPurchase.Status);
                Assert.Single(await workerFirstCheck.CourseEntitlements.AsNoTracking()
                    .Where(item => item.CoursePurchaseId == secondPurchase.Id).ToListAsync());
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText =
                $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
        }
    }
    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "backend", "database", "migrations")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException(
            "Could not locate backend/database/migrations from the test output directory.");
    }

}
