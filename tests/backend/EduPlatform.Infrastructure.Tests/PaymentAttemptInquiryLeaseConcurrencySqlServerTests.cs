using EduPlatform.Domain.Commerce;
using EduPlatform.Domain.Content;
using EduPlatform.Domain.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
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
            var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
            var student = StudentAccount.Create("+989123456789", now.AddDays(-2));
            student.VerifyPhone();
            var teacher = TeacherProfile.Create(Guid.NewGuid(), "Payment lease integration teacher", now.AddDays(-2));
            var course = Course.Create(teacher.Id, "mathematics", 7, "Mathematics 7", "Integration test course", now.AddDays(-2));
            var version = course.Versions.Single();
            var purchase = CoursePurchase.Create(
                student.Id, course.Id, version.Id, teacher.Id, "Mathematics 7", 1,
                "IRR", 100_000, 0, now.AddDays(-1));
            const int attemptCount = 8;
            var attempts = Enumerable.Range(0, attemptCount)
                .Select(index => PaymentAttempt.Create(
                    purchase.Id, "test-provider", $"lease-race-{index}", now.AddMinutes(-3), now.AddMinutes(30)))
                .ToArray();

            await using (var setup = new EduPlatformDbContext(options))
            {
                await setup.Database.MigrateAsync();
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
                    .Where(item => attempts.Select(attempt => attempt.Id).Contains(item.Id))
                    .ToListAsync();

                Assert.Equal(attemptCount, persisted.Count);
                Assert.All(persisted, item =>
                    Assert.Contains(item.InquiryLeaseId, new[] { leaseOne, leaseTwo }));
                Assert.Equal(attemptCount, persisted.Select(item => item.InquiryLeaseId).Distinct().Count()
                    + (attemptCount - persisted.Count(item => item.InquiryLeaseId == leaseOne || item.InquiryLeaseId == leaseTwo)));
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
}
