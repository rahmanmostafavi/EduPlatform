using System.Collections.Concurrent;
using System.Diagnostics;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const string connectionVariable = "EDUPLATFORM_SQLSERVER_LOADTEST_CONNECTION";
const string allowVariable = "EDUPLATFORM_LOADTEST_ALLOW_DATABASE_CREATE";

if (!args.Contains("--confirm-isolated-test-database", StringComparer.Ordinal) ||
    !string.Equals(Environment.GetEnvironmentVariable(allowVariable), "YES", StringComparison.Ordinal))
{
    Console.Error.WriteLine(
        $"Refusing to run. Supply --confirm-isolated-test-database and set {allowVariable}=YES. " +
        "Use only a dedicated non-production SQL Server.");
    return 2;
}

if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Production",
        StringComparison.OrdinalIgnoreCase) ||
    string.Equals(Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), "Production",
        StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Refusing to run when ASPNETCORE_ENVIRONMENT is Production.");
    return 2;
}

var baseConnectionString = Environment.GetEnvironmentVariable(connectionVariable);
var encodedKey = Environment.GetEnvironmentVariable("IdentityRateLimiting__HmacKey");
if (string.IsNullOrWhiteSpace(baseConnectionString) || string.IsNullOrWhiteSpace(encodedKey))
{
    Console.Error.WriteLine($"Set {connectionVariable} and IdentityRateLimiting__HmacKey.");
    return 2;
}

int workers;
int requestsPerWorker;
try
{
    ValidateArguments(args);
    workers = ReadBoundedInt(args, "--workers", 16, 1, 128);
    requestsPerWorker = ReadBoundedInt(args, "--requests-per-worker", 100, 1, 5000);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine($"Invalid arguments: {exception.Message}");
    Console.Error.WriteLine("Usage: --confirm-isolated-test-database [--workers 1..128] [--requests-per-worker 1..5000]");
    return 2;
}
var warmupPerWorker = Math.Min(10, requestsPerWorker);
var databaseName = $"EduPlatformRateLimitLoad_{Guid.NewGuid():N}";
var masterBuilder = new SqlConnectionStringBuilder(baseConnectionString)
{
    InitialCatalog = "master",
    ConnectTimeout = 10,
    Pooling = true
};
var databaseCreated = false;

try
{
    await using (var master = new SqlConnection(masterBuilder.ConnectionString))
    {
        await master.OpenAsync();
        await using var create = master.CreateCommand();
        create.CommandText = $"CREATE DATABASE [{databaseName}]";
        await create.ExecuteNonQueryAsync();
        databaseCreated = true;
    }

    var databaseBuilder = new SqlConnectionStringBuilder(baseConnectionString)
    {
        InitialCatalog = databaseName,
        ConnectTimeout = 10,
        Pooling = true
    };
    var options = new DbContextOptionsBuilder<EduPlatformDbContext>()
        .UseSqlServer(databaseBuilder.ConnectionString)
        .Options;

    await using (var db = new EduPlatformDbContext(options))
        await db.Database.MigrateAsync();

    var settings = new Dictionary<string, string?>
    {
        ["ConnectionStrings:EduPlatform"] = databaseBuilder.ConnectionString,
        ["IdentityRateLimiting:HmacKey"] = encodedKey
    };
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(settings)
        .Build();
    var store = new IdentityRateLimitStore(configuration);

    var bucketSets = Enumerable.Range(0, workers).Select(worker => new[]
    {
        new IdentityRateLimitBucket("load.network.v1", "network:loadtest", 86400, 1_000_000),
        new IdentityRateLimitBucket("load.identifier.v1", $"account:worker:{worker}", 86400, 1_000_000),
        new IdentityRateLimitBucket("load.action.v1", "action:loadtest", 86400, 1_000_000),
        new IdentityRateLimitBucket("load.global.v1", "global:loadtest", 86400, 1_000_000)
    }).ToArray();

    Console.WriteLine($"Isolated database: {databaseName}");
    Console.WriteLine($"Workers: {workers}; measured requests per worker: {requestsPerWorker}");
    Console.WriteLine("Applying warm-up requests...");

    await Parallel.ForEachAsync(Enumerable.Range(0, workers), new ParallelOptions
    {
        MaxDegreeOfParallelism = workers
    }, async (worker, cancellationToken) =>
    {
        for (var i = 0; i < warmupPerWorker; i++)
        {
            var allowed = await store.TryConsumeAsync(bucketSets[worker], cancellationToken);
            if (!allowed)
                throw new InvalidOperationException("Warm-up request was unexpectedly rate limited.");
        }
    });

    var latencies = new ConcurrentBag<double>();
    long failures = 0;
    long rejected = 0;
    var totalRequests = checked(workers * requestsPerWorker);
    using var limiter = new SemaphoreSlim(workers, workers);
    var stopwatch = Stopwatch.StartNew();

    var tasks = Enumerable.Range(0, workers).Select(async worker =>
    {
        await limiter.WaitAsync();
        try
        {
            for (var i = 0; i < requestsPerWorker; i++)
            {
                var requestTimer = Stopwatch.StartNew();
                try
                {
                    var allowed = await store.TryConsumeAsync(bucketSets[worker], CancellationToken.None);
                    if (!allowed)
                        Interlocked.Increment(ref rejected);
                }
                catch
                {
                    Interlocked.Increment(ref failures);
                }
                finally
                {
                    requestTimer.Stop();
                    latencies.Add(requestTimer.Elapsed.TotalMilliseconds);
                }
            }
        }
        finally
        {
            limiter.Release();
        }
    });

    await Task.WhenAll(tasks);
    stopwatch.Stop();

    var ordered = latencies.Order().ToArray();
    Console.WriteLine();
    Console.WriteLine("SQL Server distributed identity rate-limit load test");
    Console.WriteLine($"Completed: {ordered.Length:N0}/{totalRequests:N0}");
    Console.WriteLine($"Elapsed: {stopwatch.Elapsed.TotalSeconds:F2}s");
    Console.WriteLine($"Throughput: {ordered.Length / stopwatch.Elapsed.TotalSeconds:F2} requests/s");
    Console.WriteLine($"Failures: {failures:N0}; unexpected rejections: {rejected:N0}");
    Console.WriteLine($"Latency ms: p50={Percentile(ordered, 0.50):F2}, p95={Percentile(ordered, 0.95):F2}, p99={Percentile(ordered, 0.99):F2}, max={(ordered.Length == 0 ? 0 : ordered[^1]):F2}");

    return failures == 0 && rejected == 0 && ordered.Length == totalRequests ? 0 : 1;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Load test failed: {exception.GetType().Name}: {exception.Message}");
    return 1;
}
finally
{
    if (databaseCreated)
    {
        try
        {
            // Release pooled sessions targeting the temporary database before forcing it offline.
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
            await drop.ExecuteNonQueryAsync();
            Console.WriteLine($"Removed isolated test database: {databaseName}");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(
                $"Could not remove isolated database {databaseName}. " +
                $"Manual cleanup is required. Error type: {exception.GetType().Name}.");
        }
    }
}

static void ValidateArguments(string[] arguments)
{
    var allowed = new HashSet<string>(StringComparer.Ordinal)
    {
        "--confirm-isolated-test-database", "--workers", "--requests-per-worker"
    };
    var seen = new HashSet<string>(StringComparer.Ordinal);
    for (var index = 0; index < arguments.Length; index++)
    {
        var argument = arguments[index];
        if (!allowed.Contains(argument))
            throw new ArgumentException($"Unknown argument: {argument}.");
        if (!seen.Add(argument))
            throw new ArgumentException($"Argument supplied more than once: {argument}.");
        if (argument is "--workers" or "--requests-per-worker")
        {
            if (index + 1 >= arguments.Length || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Missing value for {argument}.");
            index++;
        }
    }
}

static int ReadBoundedInt(string[] arguments, string name, int defaultValue, int minimum, int maximum)
{
    var index = Array.IndexOf(arguments, name);
    if (index < 0)
        return defaultValue;
    if (index + 1 >= arguments.Length ||
        !int.TryParse(arguments[index + 1], out var value) ||
        value < minimum || value > maximum)
        throw new ArgumentException($"{name} must be an integer between {minimum} and {maximum}.");
    return value;
}

static double Percentile(double[] sorted, double percentile)
{
    if (sorted.Length == 0)
        return 0;
    var index = (int)Math.Ceiling(percentile * sorted.Length) - 1;
    return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
}
