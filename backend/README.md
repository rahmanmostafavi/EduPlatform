# Backend

.NET 10 solution with Clean Architecture project boundaries:

- `src/EduPlatform.Domain` — student account domain model and lifecycle invariants
- `src/EduPlatform.Application` — registration, pending-account OTP resend, phone verification, and persistence/OTP contracts
- `src/EduPlatform.Infrastructure` — EF Core SQL Server repository, DbContext, and development OTP engine
- `src/EduPlatform.Api` — HTTP API host, health endpoints, identity routes, and IP rate limiting

## Run locally

With the .NET 10 SDK:

```bash
dotnet run --project src/EduPlatform.Api
```

Health endpoints:

- `GET /api/v1/health`
- `GET /health`

Identity endpoints:

- `POST /api/v1/identity/register` — request registration and OTP
- `POST /api/v1/identity/verify-phone` — verify OTP and activate the pending account

The API only configures SQL Server infrastructure when `ConnectionStrings:EduPlatform` is supplied. Identity routes return `503` until both a database repository and `IOneTimePasswordDelivery` implementation are registered. The initial schema is available as `database/migrations/001_student_accounts.sql`; it is intentionally not applied automatically by the API.

## Identity implementation status

The Domain layer includes `PendingVerification`, `Active`, and `Suspended` student account statuses and Iranian mobile E.164 validation. Application use cases create pending accounts, allow OTP resend for pending accounts, and activate an account after successful verification. The SQL Server repository enforces a unique phone index and translates duplicate-key race errors.

The current OTP engine is single-process, memory-backed development code: six-digit cryptographically random codes, SHA-256 hashes held in memory, three-minute expiry, a five-attempt cap, one-time verification, and a 60-second resend cooldown. API endpoints also enforce an in-memory per-IP fixed-window rate limit. These protections are development groundwork only; do not deploy the OTP engine or IP limiter in a multi-instance or production environment without distributed storage and shared rate limiting. SMS vendor integration remains outstanding.
