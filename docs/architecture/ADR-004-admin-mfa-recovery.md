# ADR-004: Administrator MFA replacement and recovery

- Status: Proposed
- Date: 2026-12-26
- Scope: Administrator TOTP replacement, recovery-code rotation, and loss-of-factor recovery

## Context

The initial administrator bootstrap supports password creation and first-time TOTP enrollment. An administrator can sign in with a one-time recovery code and can replace an authenticator through a server-bound pending challenge. Total loss of the password and every MFA factor has no self-service recovery path.

A normal authenticated browser session is not sufficient evidence to replace MFA: theft of that session must not become a permanent account-takeover path.

## Implemented replacement flow

### 1. Start replacement

The current endpoint requires:

- An authenticated administrator access token with an active server-side session.
- The dedicated `admin.security.manage-mfa` permission, evaluated against current database-backed permissions.
- Fresh password verification.
- Exactly one existing-factor proof: a current TOTP code or an unused recovery code.
- Atomic consumption of the TOTP time step or recovery code within the challenge-creation transaction.

The server creates a pending encrypted TOTP secret with a 10-minute expiry. The active authenticator remains unchanged. The begin response returns the plaintext secret and provisioning URI once; confirmation does not accept a client-supplied secret and instead reads the encrypted pending challenge from server-side state. Failed begin attempts append a generic `admin.mfa.replacement.begin.failed` audit event without recording supplied credentials.

A recovery code used at begin is consumed immediately. Confirmation independently requires exactly one existing-factor proof, so the administrator must use a later unused TOTP time step or a different unused recovery code at confirmation. The current TOTP step accepted at begin is atomically advanced in SQL Server and cannot be replayed.

### 2. Confirm replacement and rotate recovery codes

Confirmation requires:

- The active administrator session and `admin.security.manage-mfa` permission at the API boundary.
- Password re-authentication.
- Exactly one existing-factor proof: a current TOTP code or an unused recovery code.
- A valid TOTP code from the pending authenticator before the 10-minute challenge expires.

The service enforces monotonic TOTP steps so an already accepted step cannot be replayed and the new authenticator proof cannot move the accepted step backwards. In one SQL Server transaction it:

1. Activates the pending encrypted TOTP secret and persists its accepted time step.
2. Clears the pending challenge.
3. Consumes the supplied recovery code if that was the existing-factor proof.
4. Revokes all previous unconsumed recovery codes and stores hashes of 10 newly generated codes.
5. Revokes all prior administrator sessions.
6. Creates a fresh session after revocation.
7. Appends audit events.

The API returns the new session tokens and recovery codes once, with no-store response headers. Plaintext recovery codes are not stored in the database or audit log.

### 3. Failure and delivery behavior

SQL Server failure-injection tests verify rollback when audit persistence fails, including restoration of the prior authenticator state, recovery-code state, and sessions. The recovery-code sign-in path also rotates codes transactionally and has rollback coverage for session/audit failure.

**Known delivery limitation:** after a successful transaction, loss of the HTTP response can leave the administrator without the newly displayed recovery codes or refresh token, even though the old session and codes have been revoked. A future design should address safe, bounded result retrieval or idempotent delivery without making one-time secrets persistently retrievable or weakening replay protection.

## Recovery when all factors are unavailable

If the administrator has lost the password and all valid MFA factors, there is no self-service HTTP reset. The documented fallback is an out-of-band process requiring independent identity verification and dual control by separately authorized operators. It must not rely solely on an existing browser session, a password, or ad hoc SQL changes.

The exact operator roles, identity-verification evidence, approval records, and break-glass custody process remain deployment/governance decisions. Until those are approved and implemented, privileged administration must stop and the incident must be escalated to the designated system owner and security/database operators.

## Security and verification requirements

- Store TOTP secrets encrypted and recovery codes as one-way hashes.
- Never include passwords, TOTP values, provisioning URIs, secrets, or recovery codes in logs, audit records, exceptions, or telemetry.
- Apply account-aware and distributed throttling in addition to the current process-local IP limiter.
- Configure trusted proxies explicitly before relying on forwarded client addresses.
- Use SQL Server conditional updates/constraints to prevent concurrent factor use and replay.
- Revoke all previous sessions after successful factor replacement; issue a new session only within the same transaction after old-session revocation.
- Add tests for concurrent replacement confirmation, challenge replacement, failed step-up attempts, response-loss recovery, and failure during fresh-session creation.
- Test authorization denial for non-admin identities, inactive sessions, and administrators lacking the dedicated permission.

## Current implementation limits

- The shared `identity-otp` limiter is process-local, fixed-window, IP-partitioned, and permits four requests per minute. It is not sufficient for a multi-instance production deployment and does not provide account-aware throttling.
- Trusted-proxy configuration and production alerting are not yet implemented.
- Failed MFA-replacement begin attempts are audited. The API endpoint also appends a generic `admin.mfa.replacement.confirm.rejected` event for ordinary confirmation rejection paths that return `null` before the transactional audit scope. Audit-write availability and coverage for exceptional failures (for example, an infrastructure exception before a response is produced) remain operational concerns.
- The all-factors-lost recovery process is operational governance, not an in-product feature.

## Consequences

The implemented flow requires an existing factor at both begin and confirm, in addition to password verification and the active session/permission checks. This makes challenge creation itself a step-up operation and consumes each proof atomically.

This ADR records the implemented behavior and its remaining gaps; it does not claim that production-grade distributed throttling, trusted-proxy handling, all-factors-lost recovery, or response-loss recovery is complete.
