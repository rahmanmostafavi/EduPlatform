# Identity Rate-Limit Counter Maintenance

The SQL Server-backed identity limiter stores one row per policy, keyed partition digest, and fixed UTC window. The partition value itself is never persisted.

## Retention and cleanup

- Each counter row expires after two window lengths from its window start.
- The migration creates `identity.PurgeExpiredIdentityRateLimitCounters`.
- The procedure deletes at most the requested batch size and accepts values from 1 through 5,000.
- `IdentityRateLimitCounterCleanupWorker` runs one batch of 1,000 rows every 15 minutes.
- The cleanup worker is registered only when the SQL Server infrastructure is configured.
- Cleanup failures are logged by exception type only; partition identifiers, credentials, and HMAC material are never logged.
- Cleanup is independent of request processing. A cleanup failure does not switch the limiter to an in-memory implementation.

The expiration index on `ExpiresAtUtc` supports bounded expiry scans. Multiple API instances may run the cleanup worker; each operation is a bounded SQL delete and does not change the atomic request-consumption procedure.

## Operational checks

Monitor cleanup failures and the number of expired rows deleted. If expired rows accumulate, verify that the cleanup worker is running, the SQL connection is healthy, and the migration containing the cleanup procedure has been applied. Do not manually truncate the counter table during normal operation because doing so resets active rate limits.
