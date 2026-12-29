# ADR-003: Passwordless Authentication and Session Security

- **Status:** Accepted
- **Date:** 2026-12-24
- **Decision owners:** EduPlatform product baseline

## Context

EduPlatform student accounts are identified by verified Iranian mobile numbers. Authentication must be passwordless and support account/session security across Android devices. The approved session policy is a 15-minute access token and a 30-day rotating refresh token, with 30-day inactivity expiry. Logout and relevant security changes revoke sessions.

## Decisions

1. Phone OTP is the sole student sign-in factor in V1; the mobile number must be verified before account activation.
2. Access tokens have a maximum lifetime of 15 minutes. They are short-lived and must not be used as refresh credentials.
3. Refresh tokens have a rolling 30-day lifetime and rotate on every successful refresh. Each successful rotation resets the absolute refresh-token expiry to 30 days after rotation; 30-day inactivity remains an independent expiry condition. The previous refresh token becomes invalid atomically.
4. A session expires after 30 days of inactivity, even if its refresh-token absolute expiry has not yet been reached.
5. Logout revokes the current session. Security-sensitive account changes revoke all affected sessions.
6. Refresh tokens are stored server-side only as cryptographic hashes. Raw refresh tokens are returned only once to the trusted client; logs and analytics must never contain them.
7. Refresh-token reuse after rotation is treated as a compromise signal: revoke the session/token family and record a security audit event.
8. Session/device limits are enforced server-side. The approved V1 maximum is two active devices per student account.
9. Session creation, refresh, revocation, phone change, and security-related failures produce audit events without storing OTP values, raw refresh tokens, or unnecessary personal data.
10. All token issuance and validation use UTC timestamps and an injected TimeProvider to support deterministic tests.

## Phone-number change

Changing the verified phone number requires OTP confirmation of both the current and proposed numbers, uniqueness enforcement, preservation of the permanent student identifier and all account history, an audit record, and revocation of existing sessions. The two OTPs are bound to the dedicated `student-phone-change` purpose and are verified/consumed atomically by the in-memory implementation; sign-in and registration OTPs cannot authorize this operation.

## Implementation safeguards

- OTP requests and verification are rate-limited at both IP and account/phone level.
- OTPs are cryptographically random, short-lived, single-use, and stored as hashes.
- Responses avoid revealing whether an account or OTP exists.
- Production OTP delivery must be provided by a configured SMS provider; a development in-memory implementation is not production-ready.
- SQL Server uniqueness constraints are authoritative for phone ownership.
- TLS is required for all non-local traffic.
- Secrets are supplied through deployment secret configuration, not source control.

## Implementation status (updated)

Implemented: persistent StudentSession domain and EF Core mapping; SQL Server migration (002), token-family identifier, unique refresh-token hash index and row-version concurrency; opaque refresh-token generation and SHA-256 storage; refresh rotation with a rolling 30-day expiry reset on each successful rotation; SQL serializable two-active-device limit; refresh-token reuse detection with family revocation and security audit; OTP sign-in request/verification, refresh, and refresh-token-authenticated logout endpoints; session creation/refresh/logout/reuse audit events; 15-minute HS256 access-token issuance; central JWT validation against active account/session state; and distributed SQL-backed identity rate limiting. Phone-number change now has authenticated request/confirm endpoints, requires the authenticated student account claim (account ID is never accepted from the request body), sends purpose-bound OTPs to both current and proposed numbers, rechecks new-number uniqueness, verifies/consumes both codes atomically, changes the phone in a serializable transaction, records a security audit event, and revokes every active student session.

Outstanding: production SMS provider integration; production/staging validation of OTP delivery, phone-change recovery/support flow, device-limit flows, and deployment secrets/configuration. The OTP delivery implementation remains development-only and memory-backed. Therefore, the complete production authentication/security lifecycle is not yet production-ready; registration and verification alone must not be described as complete authentication.
