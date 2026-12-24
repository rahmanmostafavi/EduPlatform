# ADR-003: Passwordless Authentication and Session Security

- **Status:** Accepted
- **Date:** 2026-12-24
- **Decision owners:** EduPlatform product baseline

## Context

EduPlatform student accounts are identified by verified Iranian mobile numbers. Authentication must be passwordless and support account/session security across Android devices. The approved session policy is a 15-minute access token and a 30-day rotating refresh token, with 30-day inactivity expiry. Logout and relevant security changes revoke sessions.

## Decisions

1. Phone OTP is the sole student sign-in factor in V1; the mobile number must be verified before account activation.
2. Access tokens have a maximum lifetime of 15 minutes. They are short-lived and must not be used as refresh credentials.
3. Refresh tokens have a maximum lifetime of 30 days and rotate on every successful refresh. The previous refresh token becomes invalid atomically.
4. A session expires after 30 days of inactivity, even if its refresh-token absolute expiry has not yet been reached.
5. Logout revokes the current session. Security-sensitive account changes revoke all affected sessions.
6. Refresh tokens are stored server-side only as cryptographic hashes. Raw refresh tokens are returned only once to the trusted client; logs and analytics must never contain them.
7. Refresh-token reuse after rotation is treated as a compromise signal: revoke the session/token family and record a security audit event.
8. Session/device limits are enforced server-side. The approved V1 maximum is two active devices per student account.
9. Session creation, refresh, revocation, phone change, and security-related failures produce audit events without storing OTP values, raw refresh tokens, or unnecessary personal data.
10. All token issuance and validation use UTC timestamps and an injected TimeProvider to support deterministic tests.

## Phone-number change

Changing the verified phone number requires OTP confirmation of both the current and proposed numbers, uniqueness enforcement, preservation of the permanent student identifier and all account history, an audit record, and revocation of existing sessions.

## Implementation safeguards

- OTP requests and verification are rate-limited at both IP and account/phone level.
- OTPs are cryptographically random, short-lived, single-use, and stored as hashes.
- Responses avoid revealing whether an account or OTP exists.
- Production OTP delivery must be provided by a configured SMS provider; a development in-memory implementation is not production-ready.
- SQL Server uniqueness constraints are authoritative for phone ownership.
- TLS is required for all non-local traffic.
- Secrets are supplied through deployment secret configuration, not source control.

## Not yet implemented

This ADR captures the accepted baseline. The persistent StudentSession domain model, EF Core mapping, SQL Server schema migration (002), token-family identifier, unique refresh-token hash index, and row-version concurrency token are now implemented. Application-level session creation and refresh-token rotation, opaque token generation and SHA-256 hashing, and SQL serializable enforcement of the two-session device limit are implemented. OTP sign-in code request/verification endpoints, refresh-token rotation endpoint, and refresh-token-authenticated logout endpoint are now wired. The domain and infrastructure tests cover session creation/rotation/revocation and EF Core mapping. Signed access-token issuance (15-minute HS256) and JWT bearer validation configuration are implemented, gated on deployment-supplied signing key (minimum 32 bytes), issuer, and audience. Route-level authorization policies and session-aware access-token revocation are not yet applied. Refresh-token reuse detection with family revocation/audit, phone-change workflow, comprehensive security audit events, and production SMS delivery remain implementation work; therefore, the full production authentication/security lifecycle is still incomplete. The existing registration/verification slice must not be described as complete authentication.
