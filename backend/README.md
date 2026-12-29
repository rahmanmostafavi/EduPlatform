# Backend

.NET 10 solution with Clean Architecture project boundaries:

- `src/EduPlatform.Domain` — student account and persistent session domain invariants
- `src/EduPlatform.Application` — registration, OTP verification/sign-in, and session lifecycle use cases
- `src/EduPlatform.Infrastructure` — EF Core SQL Server repositories, DbContext, and development OTP engine
- `src/EduPlatform.Api` — HTTP API host, health endpoints, identity routes, JWT bearer setup, and IP rate limiting

## Run locally

With the .NET 10 SDK:

```bash
dotnet run --project src/EduPlatform.Api
```

Health endpoints:

- `GET /api/v1/health`
- `GET /health`

## Identity endpoints

- `POST /api/v1/identity/register` — create pending account and request OTP
- `POST /api/v1/identity/verify-phone` — verify OTP and activate pending account
- `POST /api/v1/identity/sign-in/request-code` — request OTP for an active account (uniform response)
- `POST /api/v1/identity/sign-in/verify-code` — verify OTP, create persistent session, and issue access/refresh tokens
- `POST /api/v1/identity/session/refresh` — rotate refresh token and issue a new access token
- `POST /api/v1/identity/session/logout` — revoke the session using its current refresh token

The API only configures SQL Server infrastructure when `ConnectionStrings:EduPlatform` is supplied. Identity routes fail closed when required persistence, OTP delivery, or token signing configuration is missing. The initial SQL scripts are `database/migrations/001_student_accounts.sql` and `database/migrations/002_student_sessions.sql`; they are intentionally not applied automatically by the API.

## Access-token configuration

Configure these deployment environment variables (use secret management; never commit real values):

- `Authentication__SigningKey` — random secret with at least 32 UTF-8 bytes
- `Authentication__Issuer` — trusted issuer identifier
- `Authentication__Audience` — intended API audience

When configured, the API issues HS256 JWT access tokens with a 15-minute maximum lifetime and validates issuer, audience, signature, and expiry through JWT bearer middleware. Signing configuration is optional for health-only local startup, but sign-in and refresh return `503` until it is supplied. Requests presenting a student JWT are centrally checked during JWT validation: the `account_type=student` claim, account/session identifiers, active account status, live database-backed session, and 30-day inactivity bound are enforced before endpoint authorization. Route-level authorization policies are still required to protect each non-public endpoint.

## Identity implementation status

The Domain layer includes `PendingVerification`, `Active`, and `Suspended` account statuses, Iranian mobile E.164 validation, and session rules. Session refresh credentials are opaque cryptographically random values; only SHA-256 hashes are persisted. Session creation enforces a maximum of two active devices in a SQL serializable transaction. Refresh rotation uses EF Core row-version concurrency; consumed-token reuse triggers token-family revocation and security audit. Session creation, refresh, logout, and replay events are audited. Identity API endpoints use distributed SQL-backed rate limiting.

The OTP engine is single-process, memory-backed development code: six-digit cryptographically random codes, SHA-256 hashes held in memory, three-minute expiry, a five-attempt cap, one-time verification, and a 60-second resend cooldown. Do not deploy this OTP engine in multi-instance or production environments. Outstanding identity work includes production SMS vendor integration, dual-OTP phone-change workflow, route-level authorization audit for protected endpoints, and staging validation of provider delivery and device-limit behavior.
