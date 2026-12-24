# Backend

.NET 10 solution with Clean Architecture project boundaries:

- `src/EduPlatform.Domain` — student account domain model and lifecycle invariants
- `src/EduPlatform.Application` — registration orchestration and persistence/OTP contracts
- `src/EduPlatform.Infrastructure` — EF Core SQL Server repository, DbContext, and development OTP engine
- `src/EduPlatform.Api` — HTTP API host and health endpoints

## Run locally

With the .NET 10 SDK:

```bash
dotnet run --project src/EduPlatform.Api
```

Health endpoints:

- `GET /api/v1/health`
- `GET /health`

The API only configures SQL Server infrastructure when `ConnectionStrings:EduPlatform` is supplied. The initial schema is available as `database/migrations/001_student_accounts.sql`; it is intentionally not applied automatically by the API.

## Identity implementation status

The Domain layer includes `PendingVerification`, `Active`, and `Suspended` student account statuses and Iranian mobile E.164 validation. The Application layer has a registration use case that checks duplicate phone numbers, persists the pending account, then requests an OTP. The Infrastructure layer has an EF Core SQL Server repository and unique phone-number index.

The current OTP engine is single-process, memory-backed development code: six-digit cryptographically random codes, SHA-256 hashes held in memory, three-minute expiry, a five-attempt cap, one-time verification, and a 60-second resend cooldown. It requires an implementation of `IOneTimePasswordDelivery`. Do not deploy it in a multi-instance or production environment; distributed storage and SMS vendor integration remain outstanding.
