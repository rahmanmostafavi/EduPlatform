# Student Identity & Session Acceptance Criteria

Status: engineering decomposition of the approved AUTH-000001 and DEV-000001 baseline.
Scope: API identity registration, phone verification, sign-in, refresh rotation, logout and session controls. These criteria describe current intended behavior; provider-backed OTP delivery and end-to-end device validation remain integration work.

## Registration and phone verification
- **AUTH-AC-001**: Registration accepts an Iranian mobile number in E.164 format (+989xxxxxxxxx); invalid values receive HTTP 400.
- **AUTH-AC-002**: Registration for an already registered phone is not treated as success; API responds HTTP 409 with a generic message.
- **AUTH-AC-003**: Valid registration returns HTTP 202 with account identifier and status.
- **AUTH-AC-004**: Phone verification activates an eligible account only after successful OTP verification; invalid code/account receives HTTP 400.
- **AUTH-AC-005**: OTP throttling is enforced; throttled requests return HTTP 429.
- **AUTH-AC-006**: Identity endpoints fail closed with HTTP 503 when required identity, delivery, or signing dependencies are not configured.

## Sign-in and access tokens
- **AUTH-AC-007**: Sign-in code requests return a generic response that does not reveal account eligibility.
- **AUTH-AC-008**: Successful OTP sign-in issues a session, opaque refresh token, signed access token, and explicit expiry timestamps.
- **AUTH-AC-009**: Invalid OTP or ineligible account does not issue tokens and returns HTTP 401.
- **AUTH-AC-010**: Access tokens bind identity to account and session; signing configuration must be present.

## Session lifecycle and device limit
- **DEV-AC-001**: An account may have at most two active sessions/devices; creation beyond the limit is rejected.
- **DEV-AC-002**: Session inactivity and refresh-token expiration are checked before use.
- **DEV-AC-003**: Refresh tokens are stored as hashes, not raw tokens.
- **DEV-AC-004**: Successful refresh rotates the token; consumed token is recorded in replay history.
- **DEV-AC-005**: Reuse of a consumed refresh token revokes its token family and emits a security audit event.
- **DEV-AC-006**: Concurrent refresh race does not produce multiple successful rotations; losing requests are rejected.
- **DEV-AC-007**: Token families are scoped per session/device, so replay revocation does not implicitly revoke unrelated device sessions.
- **DEV-AC-008**: Logout revokes corresponding active session and returns HTTP 204; invalid/inactive refresh token returns HTTP 401.
- **DEV-AC-009**: Every request authenticated with a student access token verifies the account is active and the bound server-side session is not revoked, expired, or inactive; a revoked session or missing/inactive account is rejected before the endpoint handler runs. Course payment initiation is included in this central validation.
- **DEV-AC-010**: Phone-number change revokes all active sessions in the same database transaction as the phone update; subsequent requests using access tokens bound to those sessions are rejected immediately by central JWT validation.

## Audit and verification
- **SEC-AC-001**: Session creation, successful refresh, logout, replay detection, and relevant race outcomes are audit-recorded.
- **SEC-AC-002**: Audit records must not contain raw OTPs, access tokens, or refresh tokens.
- **QA-AC-001**: Backend CI builds solution and runs automated identity/session tests on each change.
- **QA-AC-002**: Before production readiness, verify OTP delivery with real provider, SQL Server persistence, rate-limit behavior, and two-device flows in staging.
