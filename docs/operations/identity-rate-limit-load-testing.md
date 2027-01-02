# SQL Server Identity Rate-Limit Load Test

The opt-in console harness measures the real `IdentityRateLimitStore` and SQL stored procedure using an isolated, temporary database. It reports throughput, p50/p95/p99/max latency, failures, and unexpected rejections.

## Safety requirements

- Run only against a dedicated non-production SQL Server instance or isolated non-production SQL environment.
- Do not use production credentials, production hosts, or production connection strings.
- The tool creates a uniquely named database, applies the EF Core migrations, and attempts to drop that database when finished.
- The SQL login therefore needs permission to create and drop databases. If cleanup fails, the tool prints the generated database name for manual removal.
- The tool refuses to run unless both explicit opt-in controls are present and refuses when `ASPNETCORE_ENVIRONMENT=Production`.
- Never put credentials or HMAC keys in source control, command-line arguments, shell history, or logs.

## Environment

Set these variables in a secure local shell session:

- `EDUPLATFORM_SQLSERVER_LOADTEST_CONNECTION`: connection string to the isolated non-production SQL Server; its initial catalog is replaced by a generated temporary database name.
- `EDUPLATFORM_LOADTEST_ALLOW_DATABASE_CREATE=YES`: explicit permission to create the temporary test database.
- `IdentityRateLimiting__HmacKey`: base64-encoded random key of at least 32 bytes, supplied through a secure secret mechanism.

## Run

From the repository root:

```bash
dotnet run --project tools/IdentityRateLimitLoadTest/IdentityRateLimitLoadTest.csproj -- --confirm-isolated-test-database --workers 16 --requests-per-worker 100
```

The defaults are 16 concurrent workers and 100 measured requests per worker, preceded by up to 10 warm-up requests per worker. Supported ranges are 1–128 workers and 1–5,000 measured requests per worker.

Run separate passes at 1, 8, 16, 32, 64, and 128 workers. Keep the SQL Server tier, network path, runtime, and other workload conditions consistent. Record the SQL Server edition/tier, CPU/memory, database compatibility level, API/worker host resources, and network latency with each result.

## Interpretation

This harness calls the store directly and measures the SQL-backed atomic four-bucket operation, including connection acquisition/opening, HMAC generation, serialization, and stored-procedure execution. It does not measure HTTP routing, TLS, reverse proxies, authentication middleware, or end-to-end API throughput.

The shared network, action, and global buckets intentionally create hot rows, so the results expose contention in the current global safety design. Do not tune production limits based on one run. Repeat each concurrency level and investigate SQL waits, deadlocks, CPU, connection pool saturation, and p95/p99 latency before selecting a production capacity target.

A successful run requires every measured request to be allowed and no store failures. This is a capacity measurement, not a production-readiness approval.
