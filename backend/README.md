# Backend

.NET 10 modular monolith with Clean Architecture boundaries:

- `src/EduPlatform.Domain` — student, teacher, administrator, session, OTP, commerce, and offline-license invariants.
- `src/EduPlatform.Application` — identity, account lifecycle, authorization, purchase/payment, catalog, and offline-license use cases.
- `src/EduPlatform.Infrastructure` — EF Core SQL Server persistence, identity repositories, OTP orchestration, rate-limit storage, and security workers.
- `src/EduPlatform.Api` — HTTP endpoints, JWT authentication, authorization policies, trusted-proxy handling, and production readiness checks.

## Run locally

With the .NET 10 SDK:

```bash
dotnet run --project src/EduPlatform.Api
```

Health endpoints:

- `GET /api/v1/health`
- `GET /health`

The API configures SQL Server infrastructure when `ConnectionStrings:EduPlatform` is supplied. Development/test startup can run without production signing configuration, but protected identity operations remain unavailable until their required dependencies are configured.

## Identity and session capabilities

The current implementation includes:

- Student registration, phone verification, OTP sign-in, and phone-number change.
- SQL-backed OTP challenge persistence and verification when `Identity:Otp:HmacKey` is configured; HMAC digests are persisted instead of plaintext OTP values.
- Purpose separation, expiry, resend cooldown, attempt limits, one-time consumption, and atomic dual-phone verification for phone changes.
- Persistent student and teacher sessions, 15-minute access tokens, refresh-token rotation, replay detection, and token-family revocation.
- Lost-response refresh recovery bound to a client-generated request ID and a short recovery window.
- Active-session listing, logout, logout-all, and a maximum of two active student devices.
- Database-backed authorization and security audit events.
- Administrator bootstrap, password hashing, TOTP MFA, recovery codes, session controls, and permission-based authorization.
- SQL-backed distributed identity rate limiting and configurable trusted-proxy boundaries.

The Android student app includes encrypted credential storage, refresh coordination, logout cleanup, account-deletion flow, and offline-license client foundations.

## Configuration and production gate

Use secret management for all deployment secrets; never commit real values.

- `ConnectionStrings__EduPlatform` — SQL Server connection string.
- `Authentication__SigningKey` — random secret with at least 32 UTF-8 bytes.
- `Authentication__Issuer` and `Authentication__Audience` — trusted token issuer and intended API audience.
- `Identity__Otp__HmacKey` — base64-encoded random key of at least 32 bytes.
- Dedicated AES-256-GCM keys are also required for the student refresh-recovery and administrator MFA recovery-result protection features; see the deployment documents.

**Production startup is intentionally blocked.** The SQL-backed OTP service exists, but the default registered OTP delivery adapter is `UnconfiguredOneTimePasswordDelivery`; no real SMS provider has been selected or integrated. Do not remove the readiness gate or use a configuration flag to bypass it. Production OTP delivery, staging evidence, monitoring, alerting, trusted-proxy verification, and load validation remain release gates. See [the production readiness gate](../docs/deployment/production-startup-readiness-gate.md).

If `Identity:Otp:HmacKey` is absent in development, infrastructure uses the in-memory OTP service. That fallback is for local development only and is not safe for multi-instance deployment.

## Database changes

The repository contains EF Core migrations under `src/EduPlatform.Infrastructure/Persistence/Migrations` and separately maintained SQL scripts under `database/migrations`. The API does not automatically execute the standalone SQL scripts. Review and apply those scripts through the database deployment process in dependency order; do not assume that running the API applies them.

SQL Server integration tests require `EDUPLATFORM_SQLSERVER_TEST_CONNECTION`. A test run that omits this variable does not validate SQL Server integration behavior. See the CI workflows and the deployment/security documentation for the required evidence.

## Current limitations

- A production SMS provider and end-to-end delivery verification are not implemented.
- Payment-provider selection, credentials, provider-backed callback verification, and staging reconciliation remain incomplete.
- Offline media licensing foundations exist, but end-to-end protected media packaging, encrypted download/playback, renewal, and device-level acceptance testing remain.
- Complete learning workflows (assessments, results, progress synchronization, teacher Q&A), final admin/teacher operational screens, and production operations/release evidence remain to be completed.
- The CI results for the latest branch head must be checked before treating a change as validated.
