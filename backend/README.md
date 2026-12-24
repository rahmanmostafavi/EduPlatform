# Backend

.NET 10 solution with Clean Architecture project boundaries:

- `src/EduPlatform.Domain` — domain model and invariants
- `src/EduPlatform.Application` — use-case ports and application contracts
- `src/EduPlatform.Infrastructure` — adapters (implementation pending)
- `src/EduPlatform.Api` — HTTP API host

## Run locally

With the .NET 10 SDK:

```bash
dotnet run --project src/EduPlatform.Api
```

Health endpoints:

- `GET /api/v1/health`
- `GET /health`

## Current identity groundwork

The Domain layer includes a student account lifecycle (`PendingVerification`, `Active`, `Suspended`) and Iranian mobile number validation in E.164 form. The Application layer defines persistence and OTP service interfaces. No OTP provider, database repository, or production authentication/session flow is wired yet.
